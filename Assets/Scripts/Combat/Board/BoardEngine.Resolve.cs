using System;
using System.Collections.Generic;

namespace CombatBoard
{
    public partial class BoardEngine
    {
        /// <summary>
        /// Resolve a round.<br/>
        /// preview: works on a copy and deals no damage, everything else is exact. For what the player sees pass KnownPlan as enemyPlan.<br/>
        /// record: keep who stood where before and after every action, for the screen.
        /// </summary>
        public BoardRound Simulate(BoardBattle battle, List<BoardOrder> enemyPlan, List<BoardOrder> allyPlan, List<BoardOrder> extraPlan, bool preview, bool record)
        {
            return new Resolver(this, preview ? battle.Copy() : battle, preview, record).Run(enemyPlan, allyPlan, extraPlan);
        }

        /// <summary>One round being played. Lives as long as that takes.</summary>
        class Resolver
        {
            readonly BoardEngine E;
            readonly BoardRules R;
            readonly BoardBattle b;
            readonly BoardActor[] A;
            readonly bool preview, record;
            readonly BoardStep[] last;
            readonly List<int> lastOrder;
            readonly int[] count;
            readonly BoardRound round = new BoardRound();
            readonly List<BoardStep> all = new List<BoardStep>();
            BoardStep now;

            public Resolver(BoardEngine engine, BoardBattle battle, bool preview, bool record)
            {
                E = engine; R = engine.Rules; b = battle; A = battle.Actors;
                this.preview = preview; this.record = record;
                last = (BoardStep[])battle.Last.Clone();
                lastOrder = new List<int>(battle.LastOrder);
                count = new int[A.Length];
            }

            public BoardRound Run(List<BoardOrder> enemyPlan, List<BoardOrder> allyPlan, List<BoardOrder> extraPlan)
            {
                var list = new List<BoardStep>();
                var triggers = new List<BoardStep>();
                foreach (var i in enemyPlan) list.Add(Wrap(i));
                if (allyPlan != null) foreach (var i in allyPlan) list.Add(Wrap(i));
                for (int i = 0; i < list.Count; i++) list[i].Index = i; // full ties are resolved in this order
                all.AddRange(list);
                LoseDelayed();
                for (int i = 0; i < A.Length; i++) if (A[i].Hands == null) StartingHands(A[i]);
                if (record) round.Start = BoardBattle.Snapshot(A);

                int slot = 0;
                while (list.Count > 0 || triggers.Count > 0)
                {
                    BoardStep f = null;
                    foreach (var i in list) if (i.Reacted) f = i;
                    f = Pick(triggers, f);
                    if (f == null) f = Pick(list, null);
                    if (f.Slot > slot) // everybody is done with their 1st action (2nd...)
                    {
                        FinishMoves(slot++);
                        if (b.Result != BoardResult.Ongoing) break;
                        continue;
                    }
                    if (!f.Reacted && f.LostTo == 0 && A[f.Owner].CanAct)
                    {
                        bool added = false;
                        foreach (int id in lastOrder)
                        {
                            var o = last[id];
                            if (o.Owner == f.Owner || o.Round != f.Round) continue;
                            var c = React(o, f);
                            if (c != null) { triggers.Add(c); added = true; }
                        }
                        f.Reacted = true;
                        if (added) continue;
                    }
                    list.Remove(f);
                    triggers.Remove(f);
                    Append(f);
                    if (b.Result != BoardResult.Ongoing) break;
                }

                if (b.Result == BoardResult.Ongoing) FinishMoves(slot);

                foreach (int n in count) round.MaxActions = Math.Max(round.MaxActions, n);
                if (b.Result == BoardResult.Ongoing && extraPlan != null)
                {
                    var extra = new List<BoardStep>();
                    foreach (var x in extraPlan) if (ExtraAllowed(x.Owner)) { var w = Wrap(x); w.IsExtra = true; w.Slot = 99; extra.Add(w); }
                    while (extra.Count > 0)
                    {
                        var f = Pick(extra, null);
                        extra.Remove(f);
                        Append(f);
                        if (b.Result != BoardResult.Ongoing) break;
                    }
                    if (b.Result == BoardResult.Ongoing) FinishMoves(PartyPlan.ExtraSlot);
                }
                if (b.Result == BoardResult.Ongoing) foreach (var a in A) a.Evasion = 0;
                round.Final = A;
                round.ExtraAllowed = new bool[A.Length];
                for (int i = 0; i < A.Length; i++) round.ExtraAllowed[i] = ExtraAllowed(i);
                if (preview) return round;

                if (record) round.Final = BoardBattle.Snapshot(A);
                if (b.Result == BoardResult.Ongoing && b.Round + 1 >= R.TurnLimit) b.Result = BoardResult.Draw;
                for (int i = 0; i < A.Length; i++) A[i].PrevCount = Math.Max(2, count[i]);
                b.Last = last;
                b.LastOrder = lastOrder;
                b.Round++;
                b.Started = false;
                return round;
            }

            /// <summary>Everybody is done with this slot: all moves that are far enough change column now.<br/>
            /// Whoever waited longest or moved first goes first, so of two running into each other the faster one arrives and blocks the other.
            /// Repeated until nobody gets anywhere, so a blocker who leaves as well holds nobody up</summary>
            void FinishMoves(int slot)
            {
                var movers = new List<BoardActor>();
                foreach (var a in A) if (a.Dir != 0 && a.Still) movers.Add(a);
                foreach (var w in round.Steps) if (w.Slot == slot && w.Move != null && A[w.Owner].Dir != 0 && !movers.Contains(A[w.Owner])) movers.Add(A[w.Owner]);
                var veiled = preview ? null : E.InDark(b);
                for (bool again = true; again;)
                {
                    again = false;
                    foreach (var a in movers)
                    {
                        int from = a.Pos;
                        if (!a.CanAct || !E.Settle(b, a)) continue;
                        again = true;
                        a.Dropped = ResetPickUp(a.Dropped); // walked away from a half-done pick up
                        round.Moves.Add(new BoardColumnChange { Actor = a.Index, Slot = slot, From = from, To = a.Escaped ? -1 : a.Pos, Secret = veiled != null && veiled.Contains(a.Index) && (a.Escaped || E.InDark(b).Contains(a.Index)) });
                        if (!a.Escaped) continue;
                        var by = last[a.Index];
                        if (by != null && by.Round == b.Round) Say(by, "flee_escapes", a.Index);
                        DropOut(a);
                    }
                }
                foreach (var a in A)
                {
                    a.Still = true;
                    a.RushTarget = -1;
                }
                Finish();
                if (record && slot != PartyPlan.ExtraSlot) round.SlotEnds.Add(BoardBattle.Snapshot(A));
            }

            bool ExtraAllowed(int id) { return round.MaxActions >= 3 && A[id].CanPush && A[id].CanAct && count[id] <= 2; }

            BoardStep Wrap(BoardOrder i)
            {
                var w = new BoardStep { Order = i, Owner = i.Owner, Action = i.Action, Target = i.Target, Slot = i.Slot, Take = i.Take, Delay = i.Delay, Round = b.Round };
                w.Weapon = WeaponFor(A[i.Owner], i.Action, i.Weapon);
                w.WeaponTags = (w.Weapon ?? A[i.Owner].Weapon).Tags;
                if (!preview) w.Messages = new List<BoardMessage>();
                return w;
            }

            /// <summary>An action delayed beyond what is free costs the next one</summary>
            void LoseDelayed()
            {
                int slots = 0;
                foreach (var w in all) slots = Math.Max(slots, w.Slot + 1);
                for (int slot = 0; slot < slots; slot++) foreach (var w in all)
                {
                    if (w.Slot != slot || w.LostTo > 0 || w.Delay <= A[w.Owner].FreeDelay) continue;
                    var next = Planned(w.Owner, slot + 1);
                    if (next != null) next.LostTo = slot + 1;
                }
            }
            BoardStep Planned(int owner, int slot)
            {
                foreach (var x in all) if (x.Owner == owner && x.Slot == slot) return x;
                return null;
            }

            /// <summary>The fight starts: whatever weapon is used first is already in hand</summary>
            void StartingHands(BoardActor a)
            {
                var own = new List<BoardStep>();
                foreach (var w in all) if (w.Owner == a.Index && w.LostTo == 0) own.Add(w);
                SortStable(own, (x, y) => x.Slot - y.Slot);
                BoardStep first = null, next = null;
                foreach (var w in own) if (UsesWeapon(w)) { first = w; break; }
                var weapon = first != null ? first.Weapon : a.Weapons[0];
                a.Hands = new List<BoardWeapon> { weapon };
                Use(a, weapon);
                // the next different weapon fills the other hand if both are one-handed, unless the plan takes or stows something before that
                foreach (var w in own) if (w.Action.Hand != HandMove.None || w.Take != null || (UsesWeapon(w) && w.Weapon != weapon)) { next = w; break; }
                var light = LightOf(a);
                if (light != null) { if (weapon.Hands == 1) a.Hands.Add(light); } // the other hand holds the light
                else if (first != null && next != null && UsesWeapon(next) && next.Weapon != weapon && next.Take == null && weapon.Hands == 1 && next.Weapon.Hands == 1) a.Hands.Add(next.Weapon);
            }
            static bool UsesWeapon(BoardStep w) { return w.Weapon != null && w.Action.UsesWeapon; }

            /* ---------- order of actions ---------- */

            double SpeedOf(BoardStep w)
            {
                var act = w.Action;
                var me = A[w.Owner];
                var prev = last[w.Owner];
                if (prev != null && prev.Slot >= w.Slot && prev.Round >= w.Round) prev = null;
                double v = me.Speed + me.Roll - w.Delay + act.SpeedMod;
                if (AimedAt(prev, w) && !me.AimLost) v += R.AimedSpeed;
                if (act.RequireTags.Count > 0) v += (w.Weapon ?? me.Weapon).Balance;
                return v + ModValue(act, BoardAction.StatSpeed, prev);
            }
            /// <summary>Is this the shot that this aim was for?</summary>
            bool AimedAt(BoardStep prev, BoardStep w)
            {
                return prev != null && prev.Aim != null && prev.Target == w.Target && prev.Weapon == w.Weapon && w.Action.IsShot && E.CanHeadshot(A[w.Owner], w.Action, true, w.Weapon);
            }
            static double ModValue(BoardAction act, string stat, BoardStep prev)
            {
                double sum = 0;
                if (prev == null) return sum;
                bool withWeapon = prev.Action.RequireTags.Count > 0;
                foreach (var m in act.Mods)
                {
                    if (m.Stat != stat) continue;
                    bool has = true;
                    foreach (var t in m.RequireTags) if (!prev.Action.Tags.Contains(t) && !(withWeapon && prev.WeaponTags.Contains(t))) has = false;
                    if (has) sum += m.Value;
                }
                return sum;
            }
            /// <summary>Does c act before a?</summary>
            bool Replaces(BoardStep a, BoardStep c)
            {
                if (a.Owner == c.Owner || a.Slot != c.Slot) return c.Slot < a.Slot;
                double sa = SpeedOf(a), sc = SpeedOf(c);
                return sc > sa || (sc == sa && a.Delay > c.Delay); // tie: whoever delayed more lets the other go first
            }
            BoardStep Pick(List<BoardStep> list, BoardStep first)
            {
                foreach (var i in list) if (first == null || Replaces(first, i)) first = i;
                return first;
            }

            BoardStep React(BoardStep o, BoardStep f)
            {
                var me = A[o.Owner];
                var foe = A[f.Owner];
                var act = o.Action;
                if (act.Counter == null || !me.CanAct || me.Flee != 0 || me.Broken || o.Triggered || f.Reacted || me.Side == foe.Side) return null;
                if (Distance(me, foe) > act.CounterMaxRange) return null;
                if (Math.Max(0, Math.Truncate(A[o.Target].Evasion)) > act.CounterMaxEvasion) return null;
                o.Triggered = true;
                var w = Wrap(new BoardOrder { Owner = o.Owner, Action = act.Counter, Weapon = o.Weapon, Target = f.Owner, Slot = f.Slot });
                w.IsCounter = true;
                return w;
            }

            void Append(BoardStep w)
            {
                w.Speed = SpeedOf(w);
                w.Number = round.Steps.Count + 1;
                if (w.LostTo > 0) // nothing happens, but it still counts as an action used this round
                {
                    count[w.Owner] = w.Slot + 1;
                    w.Hidden = !A[w.Owner].CanAct;
                    if (record) w.Before = w.After = BoardBattle.Snapshot(A);
                    Fail(w, StepResult.Failure, new BoardMessage { Key = "delay_lost", Self = w.Owner, Have = w.LostTo });
                    round.Steps.Add(w);
                    return;
                }
                w.Previous = last[w.Owner];
                if (w.Previous == null) lastOrder.Add(w.Owner);
                else if (!preview) w.Previous.Previous = null; // nobody looks further back, do not keep the whole fight alive
                last[w.Owner] = w;
                if (!w.IsExtra && !w.IsCounter) count[w.Owner] = w.Slot + 1;
                if (record) w.Before = BoardBattle.Snapshot(A);
                now = w;
                bool veiled = !preview && E.InDark(b).Contains(w.Owner);
                Apply(w);
                if (!preview) // what the party gets to see of it: an attack gives its owner away, so does stepping into or out of the light
                {
                    w.Dark = E.InDark(b);
                    w.Secret = veiled && w.Compare == null && w.Dark.Contains(w.Owner);
                    if (!w.Secret) w.Dark.Remove(w.Owner);
                }
                if (record) w.After = BoardBattle.Snapshot(A);
                round.Steps.Add(w);
            }

            /* ---------- results ---------- */

            void Say(BoardStep w, BoardMessage m) { if (!preview) w.Messages.Add(m); }
            void Say(BoardStep w, string key, int self) { if (!preview) w.Messages.Add(new BoardMessage { Key = key, Self = self }); }
            void Say(BoardStep w, string key, int self, int name) { if (!preview) w.Messages.Add(new BoardMessage { Key = key, Self = self, Name = name }); }
            void Fail(BoardStep w, StepResult result, BoardMessage why)
            {
                w.Result = result;
                w.Why = why;
                Say(w, why);
            }
            void Fail(BoardStep w, string key, int self, int name = -1) { Fail(w, StepResult.Failure, new BoardMessage { Key = key, Self = self, Name = name }); }

            void Finish()
            {
                if (preview) return;
                if (!b.Any(Side.A)) b.Result = BoardResult.Defeat;
                else if (!b.Any(Side.B)) b.Result = BoardResult.Victory;
            }

            /* ---------- grapples and leaving the fight ---------- */

            /// <summary>End a hold, and the pin if nobody is left holding</summary>
            void LetGo(BoardActor x)
            {
                if (x.Hold < 0) return;
                var t = A[x.Hold];
                x.Hold = -1;
                if (t.Pinned && HolderCount(A, t.Index) == 0) t.Pinned = false; // posture is still broken: it recovers the usual way
            }
            /// <summary>Out of the fight: lets go and is let go</summary>
            void DropOut(BoardActor t)
            {
                LetGo(t);
                foreach (var x in A) if (x.Hold == t.Index) x.Hold = -1;
                t.Pinned = false;
                // wavering cowards run when it is one of them, unless that one just got away
                if (b.Wavering && t.Coward && !t.Escaped) foreach (var e in A)
                {
                    if (e.Side != Side.B || !e.CanAct || e.Flee != 0 || !e.Coward) continue;
                    LetGo(e);
                    Stop(e);
                    e.Flee = WayOut(b, e);
                    if (now != null) Say(now, "flee_starts", e.Index);
                }
                b.Wavering = Wavers(b);
            }
            /// <summary>Rider and mount become two fighters: the shared posture broke or one of them is down. The rider lands on the ground, the mount stands and acts next round</summary>
            void Dismount(BoardStep w, BoardActor t)
            {
                var m = A[t.Mount];
                t.Become(t.OnFoot);
                t.OnFoot = null;
                t.Mount = -1;
                m.Rider = -1;
                m.Pos = t.Pos;
                m.Lane = t.Lane;
                m.Home = t.Home;
                m.Posture = m.Hp;
                t.Posture = 0;
                t.PostureState = PostureState.Broken;
                t.BrokeAt = b.Round;
                t.Prone = true;
                t.Evasion = 0;
                Stop(t);
                w.Throws = t.Index;
                if (t.Hp >= 1) Say(w, "mount_thrown", t.Index, m.Index); else Say(w, "mount_alone", m.Index);
                if (!m.CanAct) DropOut(m);
            }
            /// <summary>Posture broke. Held = pinned. A lone holder is pinned by whoever they grabbed, if that is who broke them</summary>
            void BrokeIn(BoardStep w, BoardActor t, BoardActor by)
            {
                int had = t.Hold;
                LetGo(t);
                if (HolderCount(A, t.Index) == 0 && had == by.Index && by.Hold < 0 && !by.Pinned && HolderCount(A, by.Index) == 0) by.Hold = t.Index;
                var holder = FirstHolder(A, t.Index);
                if (holder != null)
                {
                    t.Pinned = true;
                    t.PostureState = PostureState.Broken;
                    w.Pins = t.Index;
                    Say(w, "grapple_pins", holder.Index, t.Index);
                    Duck(w, t); // on the ground, behind whatever stands there
                    foreach (int id in Grapplers(A, t.Index)) Duck(w, A[id]);
                }
                else if (had >= 0) { w.Frees = t.Index; Say(w, "grapple_letgo", t.Index); }
            }
            void Duck(BoardStep w, BoardActor x)
            {
                var c = CoverAt(b, x.Pos);
                if (c == null || x.Cover) return;
                x.Cover = true;
                Say(w, new BoardMessage { Key = "cover_takes", Self = x.Index, Terrain = c.ID });
            }
            /// <summary>The hold part of a grapple or bite: take hold, by size, or keep wrestling if able to. Exact, so the preview counts it too</summary>
            void Wrestle(BoardStep w, BoardActor me, BoardActor t)
            {
                if (!t.CanAct) return;
                bool bite = w.Action.Strength > 0;
                if (t.Pinned && me.Hold == t.Index && !bite)
                {
                    t.Subdued = true;
                    DropOut(t);
                    w.Subdues = t.Index;
                    Say(w, "grapple_subdues", me.Index, t.Index);
                    Finish();
                    return;
                }
                bool linked = me.Hold == t.Index || t.Hold == me.Index;
                if (linked && (bite || !E.CanWrestle(me))) return; // already holding: the bite itself does the damage
                if (!linked)
                {
                    LetGo(me);
                    me.Hold = t.Index;
                    me.Evasion = t.Evasion = 0;
                    Stop(me);
                    Stop(t);
                    if (!w.Grabbed) Say(w, "grapple_grabs", me.Index, t.Index);
                    w.Grabbed = true;
                    if (t.Pinned) Duck(w, me);
                }
                if (t.Broken) { if (!t.Pinned) BrokeIn(w, t, me); return; }
                int n = E.GripOf(me, t);
                w.GripFrom = t.Posture;
                bool broke = ModPosture(t, -n, true);
                w.GripTo = t.Posture;
                Say(w, new BoardMessage { Key = "grapple_posture", Self = t.Index, Amount = -n });
                if (!broke) return;
                Say(w, "ActionResult_tooltip_postureBreak", t.Index);
                if (t.Mount >= 0) Dismount(w, t);
                BrokeIn(w, t, me);
            }

            int PostureCap(BoardActor a) { return a.Mount >= 0 ? A[a.Mount].Hp : a.Hp; }
            /// <summary>True if this broke the posture</summary>
            bool ModPosture(BoardActor a, int v, bool attack)
            {
                a.Posture = Math.Min(Math.Max(a.Posture + v, 0), PostureCap(a));
                if (a.Posture > 0 || !attack || v > 0 || a.Broken) return false;
                a.PostureState = PostureState.Broken;
                a.BrokeAt = b.Round;
                a.Evasion = 0;
                Stop(a);
                return true;
            }

            /* ---------- hands ---------- */

            static List<BoardWeapon> Without(List<BoardWeapon> hands, BoardWeapon w)
            {
                var l = new List<BoardWeapon>(hands);
                l.Remove(w);
                return l;
            }
            static List<BoardDropped> ResetPickUp(List<BoardDropped> dropped)
            {
                bool any = false;
                foreach (var d in dropped) if (d.Step > 0) any = true;
                if (!any) return dropped;
                var l = new List<BoardDropped>();
                foreach (var d in dropped) l.Add(new BoardDropped { Weapon = d.Weapon, Pos = d.Pos });
                return l;
            }
            void PutOnGround(BoardActor me, BoardWeapon x)
            {
                me.Hands = Without(me.Hands, x);
                me.Dropped = new List<BoardDropped>(me.Dropped) { new BoardDropped { Weapon = x, Pos = me.Pos } };
            }
            bool ChangeHands(BoardStep w, BoardActor me, HandMove kind, BoardWeapon x)
            {
                if (kind == HandMove.Stow || kind == HandMove.PutDown)
                {
                    if (!me.Hands.Contains(x)) { w.Hand = new StepHand { Fail = "hand_notHeld" }; return false; }
                    if (kind == HandMove.Stow) { me.Hands = Without(me.Hands, x); w.Hand = new StepHand { Stow = x }; }
                    else { PutOnGround(me, x); w.Hand = new StepHand { PutDown = x }; } // a light keeps shining on the ground
                    Say(w, new BoardMessage { Key = kind == HandMove.Stow ? "hand_stows" : "hand_putsdown", Self = me.Index, Weapon = x });
                    return true;
                }
                BoardDropped lost = null;
                foreach (var d in me.Dropped) if (d.Weapon == x) lost = d;
                var hand = new StepHand();
                if (kind == HandMove.PickUp)
                {
                    if (lost == null || lost.Pos != me.Pos) { w.Hand = new StepHand { Fail = "hand_notHere" }; return false; }
                    int step = lost.Step + 1;
                    var l = new List<BoardDropped>();
                    foreach (var d in me.Dropped) if (d != lost) l.Add(d); else if (step < 2) l.Add(new BoardDropped { Weapon = x, Pos = lost.Pos, Step = step });
                    me.Dropped = l;
                    hand.PickUp = x;
                    hand.Step = step;
                    w.Hand = hand;
                    if (step < 2) return true;
                }
                else if (lost != null || me.Hands.Contains(x)) { w.Hand = new StepHand { Fail = lost != null ? "hand_dropped" : "hand_already" }; return false; }

                if (me.Hands.Count > 1) { hand.Drop = DropOf(me.Hands, me.Weapon); PutOnGround(me, hand.Drop); }
                me.Hands = new List<BoardWeapon>(me.Hands) { x };
                hand.Take = x;
                w.Hand = hand;
                Say(w, new BoardMessage { Key = "hand_takes", Self = me.Index, Weapon = x });
                if (hand.Drop != null) Say(w, new BoardMessage { Key = "hand_drops", Self = me.Index, Weapon = hand.Drop });
                return true;
            }

            /* ---------- one action ---------- */

            void Apply(BoardStep w)
            {
                var me = A[w.Owner];
                if (!me.CanAct) { Fail(w, "ActionResult_tooltip_cannotAct_lowHP", w.Owner); w.Hidden = true; return; }
                bool moved = me.Moved, covered = me.Cover;
                int momentum = E.MomentumOf(b, me);
                if (!w.IsCounter) me.Moved = false;
                if (me.Pinned) { Fail(w, "grapple_isPinned", me.Index); return; }
                if (me.PostureState == PostureState.Broken) { me.PostureState = PostureState.Recovery; Fail(w, "ActionResult_tooltip_cannotAct_postureBreak", me.Index); return; }
                if (me.PostureState == PostureState.Recovery)
                {
                    me.PostureState = PostureState.Neutral;
                    me.Prone = false;
                    me.Posture = me.Hp;
                    Say(w, "ActionResult_tooltip_postureRecover", me.Index);
                }
                bool grappling = InGrapple(A, me);
                if (me.Flee != 0 && !grappling) // whatever was planned: runs
                {
                    w.Action = R.Action("flee_move");
                    w.Weapon = w.Take = null;
                    w.Target = -1;
                }
                var act = w.Action;
                if (FinishReload(me)) Say(w, new BoardMessage { Key = "reloaded", Self = me.Index, Have = me.Ammo });

                var target = w.Target >= 0 ? A[w.Target] : null;
                bool linked = act.IsAttack && (me.Hold == w.Target || target.Hold == me.Index);
                if (grappling)
                {
                    if (!GrappleAllows(act, act.UsesWeapon ? w.Weapon : null)) { Fail(w, "grapple_cannot", me.Index); return; }
                    if (act.IsAttack && !Grapplers(A, me.Index).Contains(w.Target)) { Fail(w, "grapple_onlyThem", me.Index); return; }
                }
                bool grapple = act.Grab && act.Strength <= 0;
                if (grapple && !(linked ? E.CanWrestle(me) || (target.Pinned && me.Hold == w.Target) : E.CanGrab(me))) { Fail(w, "grapple_untrained", me.Index); return; }
                if (((grapple && !linked) || act.Natural) && !FreeHand(me)) { Fail(w, "grapple_noHand", me.Index); return; }

                int column = me.Pos;
                bool hidden = me.Cover; // cover lasts until the next action, except for things done while crouching behind it. Moving takes it again below
                if (hidden && !act.Reload && act.Hand == HandMove.None && !act.Grab && !grappling) me.Cover = false;
                if (w.Take != null && act.Hand == HandMove.None && !me.Hands.Contains(w.Take)) // drawn on the way here
                {
                    if (moved) ChangeHands(w, me, HandMove.Take, w.Take);
                    else w.Hand = new StepHand { Fail = "hand_noMove" };
                }
                if (act.UsesWeapon)
                {
                    if (!ReadyIn(me.Hands, w.Weapon)) { Fail(w, StepResult.Failure, new BoardMessage { Key = "weapon_notReady", Self = me.Index, Weapon = w.Weapon }); return; }
                    Use(me, w.Weapon);
                }
                if (act.Hand != HandMove.None && !ChangeHands(w, me, act.Hand, w.Weapon)) { Fail(w, StepResult.Failure, new BoardMessage { Key = w.Hand.Fail, Self = me.Index, Weapon = w.Weapon }); return; }
                if (act.Aiming && target != null && !E.CanSee(b, me, target.Pos)) { Fail(w, Sees(b, me.Pos, target.Pos) ? "sight_dark" : "sight_none", -1, w.Target); return; }
                if (act.Movement != 0)
                {
                    Move(w, me, target);
                    me.Moved = !act.IsAttack && w.Move.Dir != 0;
                    me.MovedDir = w.Move.Dir;
                    if (!preview) ModPosture(me, Math.Abs(act.Movement), false);
                }
                if (act.PostureMod != 0 && !preview)
                {
                    ModPosture(me, act.PostureMod, false);
                    Say(w, new BoardMessage { Key = "ActionResult_tooltip_postureMod", Self = me.Index, Amount = act.PostureMod });
                }
                if (act.IsAttack)
                {
                    Attack(w, me, target, linked, hidden, momentum);
                    if (act.Charge && (w.Result == StepResult.Hit || w.Result == StepResult.Blocked)) PushOn(w, me);
                }
                else Defend(w, me, target, hidden, covered, column);
            }

            void Move(BoardStep w, BoardActor me, BoardActor target)
            {
                var act = w.Action;
                int from = me.Pos, going = me.Move > 0 ? me.Dir : 0, dir = E.DoMove(b, me, act, target, w.Order.Zone);
                if (dir != 0 && me.Move > 0 && me.Flee == 0) // a melee attack on someone in that direction next: this is part of it
                {
                    BoardStep next = null;
                    foreach (var x in all) if (x.Owner == me.Index && x.Slot == w.Slot + 1 && x.LostTo == 0) { next = x; break; }
                    if (next != null && next.Action.IsAttack && !next.Action.IsShot && Ahead(me, A[next.Target], dir)) me.RushTarget = next.Target;
                }
                var wall = WallOf(b, me, dir);
                w.Move = new StepMove { Push = dir != 0 && going == dir && wall == null, Rush = me.RushTarget, Blocker = wall == null ? -1 : wall.Index, Dir = dir, Add = dir != 0 ? E.MoveOf(act) : 0, From = from, To = me.Pos, Move = me.Move, Need = E.NeedOf(b, from) };
                if (dir == 0) { if (act.Movement < 0) Say(w, "ActionResult_tooltip_moveBackFail", me.Index); }
                else if (wall != null) Say(w, new BoardMessage { Key = "path_blocked", Name = wall.Index });
            }
            /// <summary>A charge that hit goes on with the movement it has left, as long as nobody holds it</summary>
            void PushOn(BoardStep w, BoardActor me)
            {
                var m = w.Move;
                int from = me.Pos;
                while (m.Left >= E.NeedOf(b, me.Pos) && me.Pos + m.Dir >= 0 && me.Pos + m.Dir < b.Field.Columns && !Holds(b, me, m.Dir))
                {
                    foreach (var x in A) if (InWay(b, me, x, m.Dir)) { w.Breaks.Add(x.Index); Say(w, "charge_breaks", me.Index, x.Index); }
                    m.Left -= E.NeedOf(b, me.Pos);
                    me.Pos += m.Dir;
                    Arrive(b, me, m.Dir);
                }
                if (me.Pos == from) return;
                w.Stopped = false;
                m.To = me.Pos;
                Say(w, new BoardMessage { Key = "ActionResult_tooltip_moveTo", Self = me.Index, Column = me.Pos });
            }

            void Defend(BoardStep w, BoardActor me, BoardActor target, bool hidden, bool covered, int column)
            {
                var act = w.Action;
                double from = Math.Max(0, me.Evasion);
                me.Evasion = from + EvasionOf(act);
                me.GotEvasion += EvasionOf(act);
                if (act.Movement != 0 && w.Move.Dir != 0) me.Cover = CoverAt(b, me.Pos) != null;
                if (hidden && !me.Cover) { w.LeavesCover = true; Say(w, "cover_leaves", me.Index); }
                if (me.Cover && !covered)
                {
                    w.CoverTaken = CoverAt(b, me.Pos).ID;
                    Say(w, new BoardMessage { Key = "cover_takes", Self = me.Index, Terrain = w.CoverTaken });
                }
                if (act.Reload) me.Reloading = true;
                if (act.Aiming && target != null)
                {
                    w.Aim = new StepAim { GotMove = target.GotMove, GotEvasion = target.GotEvasion, Move = target.Move, Evasion = Math.Max(0, target.Evasion) };
                    me.AimLost = false;
                }
                w.Gain = new StepGain { EvasionFrom = from, EvasionTo = me.Evasion, Posture = act.PostureMod + Math.Abs(act.Movement), Dir = me.Dir, Pos = me.Pos, PosFrom = column, Moved = act.Movement != 0 };
                if (act.Movement != 0 && target != null)
                {
                    w.Gain.DistanceFrom = Math.Abs(column - target.Pos);
                    w.Gain.DistanceTo = Distance(me, target);
                    w.Gain.BestRange = E.BestRange(b, me);
                }
                w.Result = StepResult.Success;
            }

            void Attack(BoardStep w, BoardActor me, BoardActor t, bool linked, bool hidden, int momentum)
            {
                var act = w.Action;
                int reach = E.ReachOf(b, me, act, t);
                bool lunge = act.Lunge, shot = act.IsShot;
                bool unseen = shot && !Sees(b, me.Pos, t.Pos), blind = shot && !unseen && !t.Escaped && !E.CanSee(b, me, t.Pos);
                if (blind && !preview) // whoever happens to be there
                {
                    var l = new List<BoardActor>();
                    foreach (var x in A) if (x.Side == t.Side && x.CanAct && x.Pos == t.Pos) l.Add(x);
                    if (l.Count > 0) t = l[(int)Math.Floor(E.random() * l.Count)];
                    w.Target = t.Index;
                }
                if (t.Escaped) { Fail(w, StepResult.Miss, new BoardMessage { Key = "flee_gone", Name = t.Index }); return; }
                if (act.Charge)
                {
                    if (!Ahead(me, t, momentum)) { Fail(w, "charge_notReady", me.Index); return; }
                    var run = E.ChargeRun(b, me, t, momentum);
                    int from = me.Pos, far = Distance(me, t);
                    while (me.Pos != run.To) { me.Pos += run.Dir; Arrive(b, me, run.Dir); }
                    Stop(me);
                    w.Move = new StepMove { Lunge = true, Dir = run.Dir, From = from, To = me.Pos, Left = run.Left };
                    w.Breaks = run.Through;
                    foreach (int id in run.Through) Say(w, "charge_breaks", me.Index, id);
                    if (run.Hit == null) { me.Cover = false; Fail(w, StepResult.Miss, new BoardMessage { Key = "ActionResult_tooltip_insufficientReach", Have = Math.Abs(me.Pos - from), Need = far }); return; }
                    if (run.Stopped) { t = run.Hit; w.Target = t.Index; w.Stopped = true; Say(w, "charge_stopped", me.Index, t.Index); }
                }
                me.Evasion = act.Evasion;
                if (hidden && !me.Cover) { w.LeavesCover = true; Say(w, "cover_leaves", me.Index); }
                if (shot && me.Weapon.Magazine > 0)
                {
                    if (me.Ammo < 1) { Fail(w, "shot_empty", me.Index); return; }
                    if (!unseen) me.Ammo--;
                }

                // execution: known in advance if the posture was broken before the round, so the preview shows it
                BoardExecution ex = null;
                if (t.CanAct && t.Broken && !act.Natural && !act.Grab && !act.Charge && !shot)
                {
                    ex = R.Execution(DamageType(me, act));
                    if (ex != null && ((ex.GroundOnly && !t.Pinned && !t.Prone) || !Fits(me.Weapon, ex.Action))) ex = null;
                }
                if (ex != null)
                {
                    w.Execution = true;
                    w.Action = act = ex.Action;
                    Say(w, new BoardMessage { Key = "ActionResult_tooltip_attackExecution", Name = w.Target, Action = act.ID });
                }

                bool locked = !blind && AimedAt(w.Previous, w), aimed = locked && !me.AimLost;
                double evasion = Math.Max(0, Math.Truncate(t.Evasion));
                bool rushed = t.RushTarget == me.Index;
                bool head = act.Headshot && !blind && E.CanHeadshot(me, act, aimed, me.Weapon); // skilled headshot: aims as well as a normal shot
                double skill = E.ShotSkill(me, act, me.Weapon), basis = (head ? 0 : act.Tracking) + (blind ? Math.Min(0, skill) : skill);
                double total = Math.Truncate(basis + ModValue(act, BoardAction.StatTracking, w.Previous));
                // aimed: at least 0. aimed at someone else: no bonus. A penalty (repeated shots) cannot go below 0, or it would miss targets with no evasion
                double tracking = aimed ? Math.Max(0, basis) : w.Previous != null && w.Previous.Aim != null ? basis : Math.Max(total, Math.Min(0, basis));
                // what counts against this attack. Aimed: gained since the aim and still there, so an aimed shot is never worse than an unaimed one
                double move = rushed || t.Still ? 0 : t.Move, vsMove = move, vsEvasion = evasion;
                if (aimed) { vsMove = Math.Min(move, t.GotMove - w.Previous.Aim.GotMove); vsEvasion = Math.Min(evasion, t.GotEvasion - w.Previous.Aim.GotEvasion); }
                double fresh = vsMove + vsEvasion;
                int d = Distance(me, t), closest = ClosestOf(act, me.Weapon);
                bool wild = act.Headshot && !head; // a headshot without the skill never lands, not even on someone open
                bool stuck = InGrapple(A, t) && !wild, open = t.Broken && !wild; // cannot evade in a grapple or with broken posture
                bool tied = me.Hold == t.Index || t.Hold == me.Index;
                double damage = E.RawDamage(me, act);
                string type = DamageType(me, act);

                var c = w.Compare = new StepCompare
                {
                    InGrapple = stuck, CannotEvade = open || stuck, Tied = tied, Unseen = unseen, Blind = blind, Execution = ex != null, Charge = act.Charge,
                    Reach = reach, Closest = closest, Distance = d, Aimed = aimed, AimLost = locked && !aimed,
                    Tracking = tracking, TrackingBase = basis, Evasion = fresh, VsMove = vsMove, VsEvasion = vsEvasion, Ignored = move + evasion - fresh, Rush = rushed ? t.Move : 0,
                    Grip = act.Grab && !t.Pinned && (!tied || (act.Strength <= 0 && E.CanWrestle(me))) ? E.GripOf(me, t) : 0,
                    Extra = damage > 0 && tied && !shot ? me.NaturalHits : null,
                    Tough = shot ? 1 : E.Toughness(t), Steady = t.Posture > 0 ? E.Steady(t) : 1,
                    Damage = act.Charge ? E.Impact(me, t) : damage,
                    SelfHp = me.Hp, SelfPosture = me.Posture, SelfPos = me.Pos, TargetHp = t.Hp, TargetPosture = t.Posture, TargetPos = t.Pos
                };
                string part = w.Order.Part;
                if (ex != null) c.Spot = E.BestSpot(t, ex.Parts, damage, type);
                else if (tied && !string.IsNullOrEmpty(part) && damage > 0) c.Spot = E.SpotOf(part == MountSpot && t.Mount >= 0 ? A[t.Mount] : t, part == MountSpot ? WeakSpot : part, damage, type); // aimed: known in advance

                if (unseen) { Fail(w, "sight_none", -1, t.Index); return; }
                if (d > reach) { Fail(w, StepResult.Miss, new BoardMessage { Key = "ActionResult_tooltip_insufficientReach", Have = reach, Need = d }); return; }
                if (d < closest) { Fail(w, StepResult.Miss, new BoardMessage { Key = "shot_tooClose", Have = closest, Need = d }); return; }
                if (blind && preview) { Fail(w, StepResult.Unknown, new BoardMessage { Key = "sight_blind" }); return; } // nobody can tell before it is fired
                if (lunge && d > 0) // stays in the target's column whether it hits or is evaded
                {
                    int dir = Math.Sign(t.Pos - me.Pos);
                    var wall = WallOf(b, me, dir);
                    if (wall != null) { Fail(w, "path_blocked", -1, wall.Index); return; }
                    w.Move = new StepMove { Lunge = true, From = me.Pos, To = t.Pos };
                    me.Pos = t.Pos;
                    Arrive(b, me, dir);
                    Stop(me);
                    Say(w, new BoardMessage { Key = "ActionResult_tooltip_moveTo", Self = me.Index, Column = me.Pos });
                }
                t.Evasion = Math.Max(0, evasion - Math.Max(0, tracking));
                if (!open && !stuck && fresh > tracking) { Fail(w, StepResult.Miss, new BoardMessage { Key = "ActionResult_tooltip_insufficientTracking", Have = tracking, Need = fresh }); return; }

                // cover: only against shots from another column. Same steps as armor, and known in advance
                double raw = c.Damage;
                if (t.Cover && shot && d > 0)
                {
                    var cover = CoverAt(b, t.Pos);
                    double left = raw >= cover.Integrity ? raw : Math.Max(0, raw - cover.Reduce);
                    string how = left == raw ? "pierce" : left >= 1 ? "reduce" : "block";
                    c.Cover = new StepCover { Terrain = cover, From = raw, To = how == "block" ? 0 : left, How = how };
                    raw = c.Cover.To;
                    Say(w, new BoardMessage { Key = "cover_" + how, Terrain = cover.ID, Have = raw });
                    if (how == "block") { w.Result = StepResult.Blocked; return; }
                }
                w.Result = StepResult.Hit;
                var held = last[t.Index];
                if (held != null && held.Aim != null && !t.AimLost) { t.AimLost = true; c.BrokeAim = true; Say(w, "aim_lost", t.Index); }
                if (t.Reloading) { t.Reloading = false; c.BrokeReload = true; Say(w, "reload_lost", t.Index); }
                t.Dropped = ResetPickUp(t.Dropped);
                // a melee hit from outside makes a holder let go
                if (t.Hold >= 0 && !shot && !act.Grab && !Grapplers(A, t.Index).Contains(me.Index)) { LetGo(t); w.Frees = t.Index; Say(w, "grapple_letgo", t.Index); }
                if (act.Grab) Wrestle(w, me, t);
                if (preview || !t.CanAct) return;

                // natural fighters attack with everything they have, once the hold is in place (not in the action that grabs)
                bool landed = raw > 0 && Strike(w, me, t, act, raw, type);
                if (c.Extra != null) foreach (var x in c.Extra)
                {
                    if (!t.CanAct || b.Result != BoardResult.Ongoing) break;
                    Say(w, new BoardMessage { Key = "natural_too", Self = me.Index, Action = x.ID });
                    if (Strike(w, me, t, act, x.Damage, x.Type)) landed = true;
                }
                if (raw > 0 && !landed) w.Result = StepResult.Blocked;
            }

            /// <summary>One hit: armor, then close combat skill, then posture and HP. False if armor or skill absorbed all of it</summary>
            bool Strike(BoardStep w, BoardActor me, BoardActor t, BoardAction act, double damage, string type)
            {
                if (damage < 1) return false;
                // on a rider the hit lands on one of the two: whoever was aimed for in a grapple, else mostly the bigger one
                var hurt = t;
                bool riding = t.Mount >= 0;
                if (riding && (w.Compare.Spot != null ? w.Order.Part == MountSpot : E.random() < R.MountHitChance)) hurt = A[t.Mount];
                if (hurt.Worn.Count > 0)
                {
                    string part;
                    if (w.Compare.Execution) part = w.Compare.Spot.Value.Part;
                    else if (w.Compare.Spot != null) part = w.Order.Part == MountSpot ? WeakSpot : w.Order.Part;
                    else
                    {
                        var pool = R.Parts;
                        if (me.Hold == t.Index || t.Hold == me.Index) { pool = new List<string>(R.Parts); E.GapsOf(hurt, pool); }
                        part = pool[(int)Math.Floor(E.random() * pool.Count)];
                    }
                    var spot = E.SpotOf(hurt, part, damage, type);
                    if (w.Compare.Spot != null) Say(w, new BoardMessage { Key = "hits_part", Part = spot.Part });
                    if (spot.Armor != null)
                    {
                        w.Armor = spot;
                        damage = spot.Damage;
                        Say(w, new BoardMessage { Key = "armor_" + spot.How, Armor = spot.Armor, Have = damage });
                        if (damage < 1) return false;
                    }
                }
                if (!act.IsShot) { damage *= E.Toughness(hurt); if (damage < 1) return false; }
                double steady = E.Steady(t);
                int full = (int)Math.Floor(-damage * 3 / 4), posture = Math.Max(-t.Posture, (int)Round(full * steady));
                double taken = Math.Min(-full, t.Posture / steady); // how much of the hit posture stopped
                bool leaving = t.Dir != 0, broke = ModPosture(t, posture, true);
                int before = hurt.Hp;
                // what a heavy body shrugs off is gone, it does not turn into HP damage
                int loss = Math.Min(0, (int)Math.Ceiling(-damage + taken));
                hurt.Hp = Math.Min(Math.Max(hurt.Hp + loss, 0), hurt.MaxHp);
                t.Posture = Math.Min(t.Posture, PostureCap(t));
                if (broke) Say(w, "ActionResult_tooltip_postureBreak", t.Index);
                if (broke && leaving) { w.Compare.MoveStopped = true; Say(w, "move_lost", t.Index); }
                Say(w, new BoardMessage { Key = "ActionResult_tooltip_receiveDamage", Self = hurt.Index, Amount = posture, HpDamage = hurt.Hp - before });
                bool falls = riding && (broke || hurt.Hp < 1);
                if (falls) Dismount(w, t);
                else if (broke && act.Charge && t.CanAct) { t.Prone = true; w.Fells = t.Index; Say(w, "charge_prone", t.Index); }
                if (!t.CanAct) DropOut(t);
                else if (broke && act.Natural && me.CloseCombat >= R.KnockoutLevel && (me.Hold == t.Index || t.Hold == me.Index))
                {
                    t.Subdued = true;
                    DropOut(t);
                    w.Subdues = t.Index;
                    w.Knockout = true;
                    Say(w, "cqc_knockout", me.Index, t.Index);
                }
                else if (broke || falls) BrokeIn(w, t, me);
                Finish();
                return true;
            }
        }
    }
}
