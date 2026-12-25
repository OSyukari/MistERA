using System;
using System.Collections.Generic;

namespace CombatBoard
{
    // Turns the state of a session into a BoardScreen
    public partial class BoardSession
    {
        /// <summary>Round on screen: the preview while planning, the played one after it</summary>
        BoardRound shown;
        PartyPlan current;
        /// <summary>Selected ally without a friend near at the end of the round, while a pack is around</summary>
        List<int> alone;
        /// <summary>Open row of the action order, null if none</summary>
        BoardStep hot;

        static string Signed(double v) { return BoardWords.Signed(v); }
        static UiNote Note(string text, string kind = "", string tip = "") { return new UiNote { Text = text, Kind = kind, Tip = tip }; }

        public BoardScreen View()
        {
            var b = Battle;
            var W = Words;
            W.Hidden = b.Result == BoardResult.Ongoing ? Engine.InDark(b) : new List<int>();
            current = hover ?? plan;
            shown = !Planning ? played : hover != null ? Planner.Preview(b, hover, true) : PlanRound();
            alone = AloneAfter();
            string hotKey = focus >= 0 && plan.HasCursor && current.Get(plan.CursorOwner, plan.CursorSlot) != null ? Key(plan.CursorOwner, plan.CursorSlot, false) : inspect;
            hot = null;
            foreach (var w in shown.Steps) if (Key(w) == hotKey) hot = w;

            var s = new BoardScreen
            {
                TitleAllies = W.Text("ui_combat_teamA_actions"), TitleEnemies = W.Text("ui_combat_teamB_actions"), TitleOrder = W.Ui("order"),
                Round = W.Ui("round", "n", b.Round + (b.Started ? 1 : 0)), Planning = Planning, Result = b.Result.ToString(), Hint = hot == null ? W.Ui("hint") : ""
            };
            Field(s);
            foreach (var a in b.Actors)
            {
                if (a.Rider >= 0 || W.Hidden.Contains(a.Index)) continue;
                (a.Side == Side.A ? s.Allies : s.Enemies).Add(Panel(a));
            }
            foreach (int column in DarkColumns()) s.Enemies.Add(UnknownPanel(column));
            Order(s);
            Buttons(s);
            return s;
        }

        void Buttons(BoardScreen s)
        {
            var W = Words;
            if (Battle.Result != BoardResult.Ongoing) return;
            s.Go = new UiButton { Text = W.Text(Planning ? "ui_combat_menu_execute" : "ui_combat_menu_continue"), Command = "go" };
            bool can = BoardEngine.CanResolve(Battle);
            var left = new List<int>();
            foreach (var e in Battle.Able(Side.B)) left.Add(e.Index);
            s.Resolve = new UiButton { Text = W.Ui("resolve"), Command = "resolve", Enabled = can, Tip = can ? W.Ui("resolveTip", "n", W.Names(left)) : W.Ui("resolveNo") };
            if (!Planning) return;
            bool open = false;
            foreach (var slots in plan.Slots.Values) if (slots.Contains(null)) open = true;
            int source = Planner.CopySource(plan);
            s.Auto = new UiButton { Text = W.Ui("auto"), Command = "auto", Enabled = open, Tip = W.Ui(open ? "autoTip" : "auto0") };
            s.Copy = new UiButton { Text = source >= 0 ? W.Ui("copy", "name", W.Name(source)) : W.Ui("copy0"), Command = "copy", Enabled = source >= 0, Tip = source >= 0 ? "" : W.Ui("copyNo") };
            s.Repeat = new UiButton { Text = W.Ui("repeat"), Command = "repeat", Enabled = lastPlan != null, Tip = lastPlan != null ? "" : W.Ui("repeat0") };
            s.Undo = new UiButton { Text = W.Ui("undo"), Command = "undo", Enabled = undo.Count > 0 };
        }

        List<int> DarkColumns()
        {
            var l = new List<int>();
            foreach (int id in Words.Hidden) if (!l.Contains(Actor(id).Pos)) l.Add(Actor(id).Pos);
            l.Sort();
            return l;
        }
        List<int> AloneAfter()
        {
            var l = new List<int>();
            if (!Planning) return l;
            bool pack = false;
            foreach (var e in Battle.Able(Side.B)) if (e.Swarm && e.Flee == 0 && !Words.Hidden.Contains(e.Index)) pack = true;
            if (!pack) return l;
            var party = Battle.Able(Side.A);
            foreach (var a in party)
            {
                bool friend = false;
                foreach (var x in party) if (x != a && Math.Abs(shown.Final[x.Index].Pos - shown.Final[a.Index].Pos) <= 1) friend = true;
                if (!friend) l.Add(a.Index);
            }
            return l;
        }

        /* ---------- names of actions ---------- */

        string ActionName(BoardAction act, BoardWeapon w, int zone)
        {
            string s = Words.Query(act.ID);
            if (act.Hand != HandMove.None) s += " " + Words.Weapon(w);
            if (act.Ref == MoveRef.Zone) s += " " + Words.Column(zone);
            return s;
        }
        /// <summary>As it plays out: the second move in the same direction is a Push Through, to a known column</summary>
        string PlayName(BoardStep w)
        {
            if (w.Execution) return Words.Query(w.Action.ID);
            if (w.Move != null && w.Move.Push && Actor(w.Owner).Flee == 0) return $"{Words.Query("move_push")} → {Words.Column(w.Move.From + w.Move.Dir)}";
            return ActionName(w.Action, w.Weapon, w.Order.Zone);
        }

        /* ---------- character panels ---------- */

        UiActor UnknownPanel(int column)
        {
            int target = -1;
            foreach (int id in Words.Hidden) if (Actor(id).Pos == column && (target < 0 || id == plan.Target)) target = id;
            return new UiActor
            {
                Id = target, Unknown = true, Name = Words.Ui("darkOne"), Place = Words.Column(column), Stats = Words.Ui("darkWhat"),
                Targeted = Planning && plan.Target == target, Command = Planning ? "target:" + target : ""
            };
        }

        UiActor Panel(BoardActor a)
        {
            var W = Words;
            var b = Battle;
            bool up = a.CanAct, edit = a.Side == Side.A && up && Planning && plan.Slots.ContainsKey(a.Index);
            var u = new UiActor { Id = a.Index, Ally = a.Side == Side.A, Down = !up, Name = W.Name(a.Index), Open = focus == a.Index };
            u.Targeted = Planning && plan.Target == a.Index;
            if (a.Side == Side.B && Planning && up) u.Command = "target:" + a.Index;
            var mount = a.Mount >= 0 ? Actor(a.Mount) : null;
            string hp = W.Ui("hp");
            u.Bars.Add(new UiBar { Label = mount != null ? $"{W.Ui("rider")} {hp}" : hp, Value = a.Hp, Max = a.MaxHp });
            if (mount != null) u.Bars.Add(new UiBar { Label = $"{W.Ui("mount")} {hp}", Value = mount.Hp, Max = mount.MaxHp });
            u.Bars.Add(new UiBar { Label = W.Ui("posture"), Value = a.Posture, Max = (mount ?? a).MaxHp });

            // seen at the selected slot, so hands and grapples are what its actions will find
            var seen = u.Open && plan.HasCursor ? StateAt(shown, a.Index, plan.CursorSlot) : MomentOf(Planning ? shown.Start : b.Actors, a.Index);
            int end = Planning ? shown.Final[a.Index].Pos : a.Pos;
            u.Place = W.Column(a.Pos) + (end != a.Pos && end >= 0 && end < b.Field.Columns ? $" → {W.Column(end)}" : "");
            Marks(u.Marks, a, seen);
            u.Stats = $"{W.Ui("mov")} {Meter(a.Move, a.Dir, a.Pos)} · {W.Ui("speed", "s", a.Roll > 0 ? $"{a.Speed} + {a.Roll}" : a.Speed.ToString())}";
            u.StatsTip = W.Ui("spTip", "b", a.Speed, "r", a.Roll, "f", a.FreeDelay);
            if (a.Role != BoardRole.None && up) u.Stats += " · " + W.Ui(a.Role == BoardRole.Back ? "roleBack" : "roleFront");
            if (a.Side == Side.B && Planning && up && !string.IsNullOrEmpty(b.Goals[a.Index])) u.Stats += " · " + W.Ui("goal_" + b.Goals[a.Index]);
            HandsOf(u.Hands, a, seen.A.Hands == null || seen.Free ? MomentOf(shown.Start, a.Index) : seen);
            Slots(u, a, edit);
            if (u.Open && Planning) u.Menu = Menu(a);
            return u;
        }

        /// <summary>Move built up toward the next column, with its direction</summary>
        string Meter(int move, int dir, int pos) { return $"{(dir < 0 ? "← " : "")}{move}/{Engine.NeedOf(Battle, Math.Min(Battle.Field.Columns - 1, Math.Max(0, pos)))}{(dir > 0 ? " →" : "")}"; }

        /// <summary>Broken posture, cover, grapples: now and, while planning, where this round leads</summary>
        void Marks(List<UiNote> l, BoardActor a, Moment seen)
        {
            var W = Words;
            if (a.Subdued) { l.Add(Note(W.Ui("gSubdued"), "warn")); return; }
            if (a.Escaped) { l.Add(Note(W.Ui("mGone"), "dim")); return; }
            if (!a.CanAct) return;
            string mood = a.Prone ? "mProne" : a.Broken ? "mOpen" : Engine.Waits(Battle, seen.A) ? "mHeld" : "";
            if (mood != "") l.Add(Note(W.Ui(mood), "warn", W.Ui(mood + "Tip")));
            mood = a.Flee != 0 ? "mFlee" : Battle.Wavering && a.Coward ? "mWaver" : "";
            if (mood != "") l.Add(Note(W.Ui(mood), "warn", W.Ui(mood + "Tip")));
            var cover = seen.A.Cover ? BoardEngine.CoverAt(Battle, seen.A.Pos) : null;
            if (cover != null) l.Add(Note(W.Ui("cvIn", "c", W.Query("cover_" + cover.ID)), "cover"));
            if (seen.A.Pinned)
            {
                var holders = new List<int>();
                foreach (int id in seen.With) if (Actor(id).Side != a.Side) holders.Add(id);
                l.Add(Note(W.Ui("gPinned", "n", W.Names(holders)), "grapple"));
            }
            else if (seen.With.Count > 0) l.Add(Note(W.Ui("gWith", "n", W.Names(seen.With)), "grapple"));
            if (!Planning) return;
            var end = shown.Final[a.Index];
            string then = end.Subdued ? "gWillOut" : end.Pinned && !seen.A.Pinned ? "gWillPin" : a.Side == Side.A && alone.Contains(a.Index) ? "gAlone" : "";
            if (then != "") l.Add(Note(W.Ui(then), "warn"));
        }

        /// <summary>start: free to start the fight with. held: in hand, but needs both</summary>
        static string WeaponState(Moment m, BoardWeapon w)
        {
            if (w.Hands == 0) return "ready";
            if (m.A.Hands == null) return "start";
            foreach (var d in m.A.Dropped) if (d.Weapon == w) return "dropped";
            if (!m.A.Hands.Contains(w)) return m.Free && w.Hands == 1 ? "start" : "stowed";
            return BoardEngine.ReadyIn(m.A.Hands, w) ? "ready" : "held";
        }
        void HandsOf(List<UiHand> l, BoardActor a, Moment m)
        {
            var W = Words;
            var hands = m.A.Hands ?? a.Weapons.GetRange(0, 1);
            bool both = false;
            foreach (var w in hands)
            {
                string state = WeaponState(m, w);
                var h = new UiHand { Text = W.Weapon(w), State = state == "start" ? "ready" : state, Tip = $"{W.Weapon(w)} · {W.Ui("st_" + state, "z", "")}" };
                if (w.Magazine > 0) h.Text += m.A.Reloading && w == m.A.Weapon ? " " + W.Ui("busy") : $" {BoardEngine.AmmoOf(m.A, w)}/{w.Magazine}";
                h.Both = hands.Count == 1 && w.Hands != 1;
                if (h.Both && w.Hands == 2) h.Text += " · " + W.Ui("both");
                both |= h.Both;
                l.Add(h);
            }
            if (!both) while (l.Count < 2) l.Add(new UiHand { Text = W.Ui("empty") });
        }

        void Slots(UiActor u, BoardActor a, bool edit)
        {
            var W = Words;
            int id = a.Index;
            if (!edit)
            {
                foreach (var w in shown.Steps)
                {
                    if (w.Owner != id || w.IsCounter || w.Hidden) continue;
                    if (!Planning && w.Secret && Battle.Result == BoardResult.Ongoing) continue;
                    u.Slots.Add(new UiSlot { Label = w.IsExtra ? W.Ui("ex") : W.Nth(w.Slot + 1), Text = ActionName(w.Action, w.Weapon, w.Order.Zone), Result = w.Result.ToString(), ResultText = W.Result(w.Result), Enabled = false });
                }
                return;
            }
            var s = current.Slots[id];
            int cap = Planner.Cap(Battle, id);
            u.Count = W.Ui("count", "n", s.Count);
            u.Less = new UiButton { Text = "−", Command = "less:" + id, Enabled = s.Count > 2, Tip = s.Count > 2 ? "" : W.Ui("min2") };
            u.More = new UiButton { Text = "+", Command = "more:" + id, Enabled = s.Count < cap, Tip = W.Ui(s.Count < cap ? "addTip" : a.CanPush ? "atCap" : "noAdd") };
            for (int n = 0; n < s.Count; n++) u.Slots.Add(Slot(a, n, W.Nth(n + 1), true));
            // stays in place, disabled, so nothing below shifts under the pointer
            if (Planner.EnemyMax(Battle) > 2) u.Slots.Add(Slot(a, PartyPlan.ExtraSlot, W.Ui("ex"), shown.ExtraAllowed[id]));
        }
        UiSlot Slot(BoardActor a, int slot, string label, bool enabled)
        {
            var W = Words;
            int id = a.Index;
            var o = current.Get(id, slot);
            BoardStep w = null;
            foreach (var x in shown.Steps) if (x.Owner == id && !x.IsCounter && (slot == PartyPlan.ExtraSlot ? x.IsExtra : !x.IsExtra && x.Slot == slot)) { w = x; break; }
            var u = new UiSlot { Label = label, Enabled = enabled, Command = $"slot:{id}:{slot}", Text = "-", Tip = enabled ? "" : W.Ui("exOff") };
            u.Selected = focus == id && plan.HasCursor && plan.CursorSlot == slot;
            u.Ghost = hover != null && o != null && o != plan.Get(id, slot);
            if (o == null) return Delays(u, id, slot);
            u.Text = w != null ? PlayName(w) : ActionName(o.Action, o.Weapon, o.Zone);
            if (w != null) { u.Result = w.Result.ToString(); u.ResultText = W.Result(w.Result); }
            if (o.Take != null)
            {
                u.Text += " + " + W.Weapon(o.Take);
                u.Tip = w != null && w.Hand != null && w.Hand.Fail != null ? HandText(w) : W.Ui("plusTake", "w", W.Weapon(o.Take));
            }
            if (w != null && w.LostTo > 0) u.Notes.Add(Note(W.Ui("lost"), "warn")); else if (o.Delay > 0) u.Notes.Add(Note(W.Ui("delayed"), "late"));
            return Delays(u, id, slot);
        }
        /// <summary>Arrows that move an action within its slot. They act on the real plan, also while something else is pointed at</summary>
        UiSlot Delays(UiSlot u, int id, int slot)
        {
            if (slot == PartyPlan.ExtraSlot) return u;
            var s = plan.Get(id, slot) == null ? null : Planner.DelaysOf(Battle, PlanRound(), id, slot);
            bool next = slot + 1 < plan.Slots[id].Count;
            u.Earlier = Arrow($"delay:{id}:{slot}:-1", "▲", s, false, next ? slot + 2 : 0);
            u.Later = Arrow($"delay:{id}:{slot}:1", "▼", s, true, next ? slot + 2 : 0);
            return u;
        }
        /// <summary>losable = number of the action a long delay would cost, 0 = there is none</summary>
        UiButton Arrow(string command, string text, DelaySteps s, bool later, int losable)
        {
            var W = Words;
            var u = new UiButton { Command = command, Text = text };
            int to = s == null ? -1 : later ? s.Down : s.Up, after = s == null ? -1 : later ? s.DownAfter : s.UpAfter;
            u.Enabled = to >= 0;
            if (to < 0) { u.Tip = W.Ui(s == null ? "delayNone" : later ? "isLast" : "isFirst"); return u; }
            u.Tip = !later && to == 0 ? W.Ui("noDelay") : after >= 0 ? W.Ui("actAfter", "n", W.Name(after)) : W.Ui("noDelay");
            u.Warn = to > s.Free && losable > 0;
            if (u.Warn) u.Tip += " " + W.Ui("losesNext", "n", losable);
            return u;
        }

        /* ---------- what the selected character can do ---------- */

        static readonly string[] moveOrder = { "move_base_backward", "move_base_forward", "move_keep_range" };

        UiMenu Menu(BoardActor a)
        {
            var W = Words;
            int slot = plan.CursorSlot;
            var m = new UiMenu
            {
                Close = new UiButton { Text = W.Ui("close2"), Command = "back" }, Clear = new UiButton { Text = W.Ui("clear"), Command = "clear" },
                BasicTitle = W.Ui("basic"), MoveTitle = W.Ui("mvT"), FreeMoveTitle = W.Ui("mvF"), FreeMoveHint = W.Ui("mvF2"), PartTitle = W.Ui("aimFor"), PartTip = W.Ui("aimForTip")
            };
            keys.Clear();
            var q = new Choice(this, a, PlanRound(), slot);
            foreach (var x in Engine.Rules.Actions) if (!x.HideInSelect && x.RequireTags.Count == 0 && x.Movement == 0) m.Basic.Add(Option(q, x, null));
            foreach (var w in a.Weapons)
            {
                var u = WeaponCard(q, w);
                foreach (var x in Engine.Rules.Actions) if (!x.HideInSelect && x.UsesWeapon && BoardEngine.Fits(w, x) && (!x.Reload || w.Magazine > 0)) u.Options.Add(Option(q, x, w));
                if (u.Options.Count > 0 || u.Controls.Count > 0) m.Weapons.Add(u);
            }
            if (q.S.With.Count > 0) Parts(m.Parts, q);
            else
            {
                foreach (var id in moveOrder)
                {
                    var x = Engine.Rules.Action(id);
                    if (x != null && BoardEngine.CanUse(a, x)) m.Moves.Add(Option(q, x, null)); else m.Moves.Add(null);
                }
                FreeMoves(m.FreeMoves, q);
            }
            return m;
        }

        /// <summary>Everything about the selected slot that decides which actions make sense in it</summary>
        class Choice
        {
            public BoardActor Me;
            /// <summary>At the start of the slot</summary>
            public Moment S;
            /// <summary>The same, as if the weapon to take along were already in hand</summary>
            public Moment Drawn;
            public List<BoardBattle> Moments;
            public int Target, Slot;
            /// <summary>Out of sight / too dark to make out during the whole slot, however long the action waits</summary>
            public bool Hidden, Unlit;

            public Choice(BoardSession o, BoardActor me, BoardRound r, int slot)
            {
                Me = me; Slot = slot; Target = o.plan.Target;
                S = o.StateAt(r, me.Index, slot);
                Moments = o.Moments(r, me.Index, slot);
                Drawn = S;
                if (S.A.Moved && o.arm != null && S.A.Hands != null && !S.A.Hands.Contains(o.arm))
                {
                    Drawn = new Moment { A = S.A.Clone(), With = S.With };
                    var hands = new List<BoardWeapon>(S.A.Hands);
                    if (hands.Count > 1) hands.Remove(BoardEngine.DropOf(hands, S.A.Weapon));
                    hands.Add(o.arm);
                    Drawn.A.Hands = hands;
                }
                if (Target < 0) return;
                Hidden = Unlit = true;
                if (BoardEngine.Sees(o.Battle, S.A.Pos, o.StateAt(r, Target, slot).A.Pos)) Hidden = false;
                foreach (var w in r.Steps)
                {
                    if (w.Slot != slot) continue;
                    if (BoardEngine.Sees(o.Battle, S.A.Pos, w.Before[Target].Pos) || BoardEngine.Sees(o.Battle, S.A.Pos, w.After[Target].Pos)) Hidden = false;
                }
                foreach (var m in Moments) if (o.Engine.CanSee(m, S.A, m.Actors[Target].Pos)) Unlit = false;
                if (Hidden) Unlit = false; // the bigger problem is named first
            }
            /// <summary>Who blocks this way out of the column during the whole slot, -1 = nobody</summary>
            public int Blocker(Func<BoardBattle, int> direction)
            {
                int first = -1;
                foreach (var m in Moments)
                {
                    var wall = BoardEngine.WallOf(m, S.A, direction(m));
                    if (wall == null) return -1;
                    if (first < 0) first = wall.Index;
                }
                return first;
            }
            /// <summary>Is the target in this direction at any time during the slot?</summary>
            public bool TargetAhead(int dir)
            {
                foreach (var m in Moments) if (BoardEngine.Ahead(S.A, m.Actors[Target], dir)) return true;
                return false;
            }
        }

        /// <summary>Why this action cannot be chosen for the selected slot, empty if it can. Same checks as the rules</summary>
        string Obstacle(Choice q, BoardAction x, BoardWeapon w)
        {
            var W = Words;
            var s = q.S.A;
            var with = q.S.With;
            bool grapple = x.Grab && x.Strength <= 0;
            if (s.Pinned) return W.Query("grapple_isPinned");
            if (with.Count > 0 && !BoardEngine.GrappleAllows(x, w)) return W.Query("grapple_cannot");
            if (with.Count > 0 && x.IsAttack && !with.Contains(q.Target)) return W.Query("grapple_onlyThem");
            if (grapple && !Engine.CanWrestle(q.Me) && s.Hold != q.Target) return W.Query("grapple_untrained"); // someone already held may be pinned by then: subdue needs no training
            if ((x.Natural || (grapple && !with.Contains(q.Target))) && s.Hands != null && s.Hands.Count > 1) return W.Query("grapple_noHand");
            if (w != null)
            {
                string state = WeaponState(q.Drawn, w);
                if (state != "start" && state != "ready") return W.Ui("notReady");
                if (x.IsShot && w.Magazine > 0 && BoardEngine.AmmoOf(s, w) < 1) return W.Ui("empty2");
            }
            if (x.NeedsTarget && q.Target < 0) return W.Ui("needT");
            if (q.Target < 0) return "";
            if (q.Hidden && (x.IsShot || x.Aiming)) return W.Ui("hiddenT", "n", W.Name(q.Target));
            if (q.Unlit && x.Aiming) return W.Ui("aimDark");
            if (x.Charge && !q.TargetAhead(Engine.MomentumOf(Battle, s))) return W.Text("charge_notReady");
            return "";
        }

        UiOption Option(Choice q, BoardAction x, BoardWeapon w)
        {
            var W = Words;
            string why = Obstacle(q, x, w), of = $"{x.ID}:{(w == null ? -1 : q.Me.Weapons.IndexOf(w))}";
            var u = new UiOption { Button = new UiButton { Text = W.Query(x.ID), Command = "act:" + of, Enabled = why == "", Tip = why }, Key = keys.Count + 1 };
            keys.Add(why == "" ? u.Button.Command : "");
            if (q.Slot != PartyPlan.ExtraSlot) u.Fill = new UiButton { Text = W.Ui("fill"), Tip = W.Ui("fillTip"), Command = "fill:" + of, Enabled = why == "" };
            if (why != "") return u;

            u.Button.Tip = (q.Unlit && x.IsShot ? W.Ui("darkShot") + "\n" : "") + Tooltip(q.Me, x, w);
            if (q.Slot == PartyPlan.ExtraSlot) return u;
            var r = Planner.Preview(Battle, Waited(x, w), false);
            BoardStep step = null;
            foreach (var o in r.Steps) if (o.Owner == q.Me.Index && o.Slot == q.Slot && !o.IsExtra && !o.IsCounter) { step = o; break; }
            if (step == null) return u;
            if (x.Movement != 0 && q.S.A.Move > 0 && step.Move != null && step.Move.Push) // the second move in one direction is offered as what it is
            {
                u.Push = true;
                u.Button.Text = W.Query("move_push");
                u.Button.Tip = W.Ui("pushTip");
            }
            else if (x.Movement != 0 && step.Move != null && step.Move.Blocker >= 0) u.Button.Tip = W.Ui("heldTip", "n", W.Name(step.Move.Blocker)) + "\n" + u.Button.Tip;
            var d = Planner.DelaysOf(Battle, r, q.Me.Index, q.Slot);
            if (d == null) return u;
            int losable = q.Slot + 1 < plan.Slots[q.Me.Index].Count ? q.Slot + 2 : 0;
            u.Speed = Signed(step.Speed);
            u.SpeedLate = d.Current > 0;
            u.SpeedWarn = d.Current > d.Free && losable > 0;
            u.SpeedTip = W.Ui("spdTip") + (u.SpeedWarn ? " " + W.Ui("losesNext", "n", losable) : "");
            u.Earlier = Arrow($"wait:{of}:-1", "▲", d, false, losable);
            u.Later = Arrow($"wait:{of}:1", "▼", d, true, losable);
            return u;
        }

        string Tooltip(BoardActor a, BoardAction x, BoardWeapon w)
        {
            var W = Words;
            var R = Engine.Rules;
            var l = new List<string>();
            if (x.PostureMod != 0) l.Add(W.Ui("posG", "v", Signed(x.PostureMod)));
            if (x.Evasion != 0 && x.Movement == 0) l.Add($"{W.Ui("evasion")} {Signed(x.Evasion)}");
            if (x.Aiming) l.Add(W.Ui("aimTip"));
            double skill = w != null ? Engine.ShotSkill(a, x, w) : 0;
            if (x.IsAttack) l.Add($"{W.Ui("track")} {BoardWords.Number(x.Tracking + skill)} · {W.Ui("range")} {BoardEngine.RangeOf(x, w)}");
            if (x.Movement != 0) l.Add(W.Ui(x.Ref == MoveRef.Range ? "tKeep" : x.Movement < 0 ? "tBack" : "tForward", "m", Engine.MoveOf(x)));
            else if (x.Lunge) l.Add(W.Ui("adds", "m", R.Move));
            bool aimed = false;
            foreach (var m in x.Mods)
            {
                if (m.RequireTags.Contains("aiming")) { aimed |= m.Stat == BoardAction.StatTracking; continue; }
                l.Add(W.Ui(m.Stat == BoardAction.StatTracking ? "tip" : "tipS", "v", Signed(m.Value), "t", string.Join("|", m.RequireTags)));
            }
            if (x.Charge) l.Add(W.Ui("chargeAct", "m", R.Move));
            if (x.Grab && x.Strength <= 0) l.Add(W.Ui("gTip"));
            if (x.Natural) l.Add(W.Ui("fTip"));
            if (w != null)
            {
                if (x.Reload) l.Add(W.Ui("reloadTip", "m", w.Magazine)); else if (w.Magazine > 0 && x.IsShot) l.Add(W.Ui("magTip", "m", w.Magazine));
                if (skill != 0) l.Add(W.Ui(skill < 0 ? "needSkill" : "above", "k", W.Ui("sk_" + w.Skill), "l", w.SkillLevel, "h", a.Skill(w.Skill), "v", Signed(skill)));
                int closest = BoardEngine.ClosestOf(x, w);
                if (closest > 0) l.Add(W.Ui("closeTip", "r", closest));
                if (x.Headshot) l.Add(W.Ui(Engine.CanHeadshot(a, x, false, w) ? "head2" : Engine.CanHeadshot(a, x, true, w) ? "head1" : "head0", "n", R.HeadshotAim));
                else if (aimed) l.Add(W.Ui("aimedTip"));
            }
            return string.Join("\n", l);
        }

        /// <summary>Where a weapon is and what can be done about that</summary>
        UiWeapon WeaponCard(Choice q, BoardWeapon w)
        {
            var W = Words;
            var s = q.S.A;
            string state = WeaponState(q.S, w), index = q.Me.Weapons.IndexOf(w).ToString();
            BoardDropped lost = null;
            foreach (var d in s.Dropped) if (d.Weapon == w) lost = d;
            var u = new UiWeapon { Name = W.Weapon(w), State = state, StateText = w.Hands == 0 ? "" : W.Ui("st_" + state, "z", lost != null ? W.Column(lost.Pos) : ""), StateTip = state == "start" ? W.Ui("startTip") : "" };
            if (w.Hands == 0 || (state == "start" && !q.S.Free)) return u;
            bool busy = q.S.With.Count > 0;
            void Add(string action, string text, string tip, bool enabled = true, bool warn = false)
            {
                u.Controls.Add(new UiButton { Text = text, Tip = busy ? W.Query("grapple_cannot") : tip, Enabled = enabled && !busy, Warn = warn, Command = $"hand:{action}:{index}" });
            }
            if (state == "stowed" || state == "start")
            {
                var drop = s.Hands != null && s.Hands.Count > 1 ? BoardEngine.DropOf(s.Hands, s.Weapon) : null;
                Add("weapon_take", drop != null ? W.Ui("takeDrop", "w", W.Weapon(drop)) : W.Query("weapon_take"), W.Ui("takeTip"), true, drop != null);
                u.Controls.Add(new UiButton { Text = W.Ui("takeMove"), Command = "armtake:" + index, Enabled = s.Moved && !busy, On = s.Moved && arm == w, Tip = W.Ui(s.Moved ? "takeMoveTip" : "takeMoveOff") });
            }
            else if (state == "dropped") Add("weapon_pickup", $"{W.Query("weapon_pickup")} {lost.Step}/2", W.Ui("pickTip"), lost.Pos == s.Pos);
            else if (w.IsLight) { Add("weapon_putdown", W.Query("weapon_putdown"), W.Ui("putTip")); Add("weapon_stow", W.Query("weapon_stow"), W.Ui("putOut")); }
            else Add("weapon_stow", W.Query("weapon_stow"), W.Ui("stowTip"));
            return u;
        }

        /// <summary>Left or right from where this character stands when the slot starts, wherever the target is</summary>
        void FreeMoves(List<UiButton> l, Choice q)
        {
            l.Add(FreeMove(q, -1));
            l.Add(FreeMove(q, 1));
        }
        UiButton FreeMove(Choice q, int dir)
        {
            var W = Words;
            var s = q.S.A;
            int to = s.Pos + dir;
            bool edge = to < 0 || to >= Battle.Field.Columns, push = s.Move > 0 && s.Dir == dir;
            int wall = edge ? -1 : q.Blocker(m => dir);
            string why = s.Pinned ? W.Query("grapple_isPinned") : q.S.With.Count > 0 ? W.Query("grapple_cannot") : edge ? W.Ui("noRoom") : "";
            string text = edge ? W.Ui("noRoom") : W.Column(to);
            return new UiButton { Text = dir < 0 ? "← " + text : text + " →", Enabled = why == "", Tip = why != "" ? why : wall >= 0 ? W.Ui("heldTip", "n", W.Name(wall)) : push ? $"{W.Query("move_push")}: {W.Ui("pushTip")}" : W.Ui("mvTip"), Command = $"zone:move_to_zone:{to}" };
        }

        void Parts(List<UiButton> l, Choice q)
        {
            var W = Words;
            var t = q.Target >= 0 && q.S.With.Contains(q.Target) ? Actor(q.Target) : null;
            string now = part ?? BoardEngine.WeakSpot;
            void Add(string name, string tip, bool bare) { l.Add(new UiButton { Text = W.Part(name), Tip = tip, On = name == now, Warn = bare, Command = "part:" + name }); }
            Add(BoardEngine.WeakSpot, W.Ui("aimForTip"), false);
            if (t != null && t.Mount >= 0) Add(BoardEngine.MountSpot, W.Ui("mountTip"), false);
            if (t != null)
            {
                var gaps = new List<string>();
                Engine.GapsOf(t, gaps);
                foreach (var g in gaps) Add(g, W.Ui("gapTip"), true);
            }
            foreach (var p in Engine.Rules.PartNames)
            {
                var armor = t != null ? BoardEngine.ArmorAt(t, p) : null;
                Add(p, armor != null ? $"{W.Armor(armor)} {BoardWords.Number(armor.Integrity)}" : W.Ui("noArmor"), t != null && armor == null);
            }
        }

        /* ---------- action order ---------- */

        void Order(BoardScreen s)
        {
            var W = Words;
            var b = Battle;
            if (note != "") s.Notes.Add(note);
            if (Planning)
            {
                if (W.Hidden.Count > 0) s.Notes.Add(W.Ui("darkNote"));
                foreach (var m in b.StartMessages) if (!W.Hidden.Contains(m.Self)) s.Notes.Add(W.Message(m));
            }
            int slots = 2;
            foreach (var w in shown.Steps) if (!w.IsExtra && !w.Hidden) slots = Math.Max(slots, w.Slot + 1);
            for (int i = 0; i <= slots; i++)
            {
                bool extra = i == slots;
                var block = new UiBlock { Title = extra ? W.Ui("eot") : W.Ui("block", "n", W.Nth(i + 1)), Hint = extra ? "" : W.Ui(i > 0 ? "blockThen" : "blockFast") };
                foreach (var w in shown.Steps) if (!w.Hidden && (extra ? w.IsExtra : !w.IsExtra && w.Slot == i)) block.Rows.Add(Row(w));
                ColumnChanges(block, extra ? PartyPlan.ExtraSlot : i);
                if (Planning && !extra) foreach (int column in DarkColumns()) block.Rows.Add(new UiRow { Unknown = true, Speed = "?", Owner = W.Column(column), Text = W.Ui("darkPlan") });
                if (block.Rows.Count == 0) block.Empty = W.Ui("none");
                s.Blocks.Add(block);
            }
            if (b.Result == BoardResult.Ongoing) return;
            var ran = new List<int>();
            foreach (var a in b.Actors) if (a.Escaped) ran.Add(a.Index);
            s.Notes.Insert(0, W.Query("combat_turnEnd_" + (b.Result == BoardResult.Draw ? "timeLimit" : b.Result.ToString().ToLowerInvariant())) + (ran.Count > 0 ? " · " + W.Ui("escapedN", "n", W.Names(ran)) : ""));
        }

        /// <summary>What the moves of a block come to once everybody is done: one row for all of a side who make the same change</summary>
        void ColumnChanges(UiBlock block, int slot)
        {
            var W = Words;
            var seen = new List<BoardColumnChange>();
            foreach (var m in shown.Moves)
                if (m.Slot == slot && !(Planning ? W.Hidden.Contains(m.Actor) : m.Secret && Battle.Result == BoardResult.Ongoing)) seen.Add(m);
            while (seen.Count > 0)
            {
                var first = seen[0];
                var side = Actor(first.Actor).Side;
                var who = new List<int>();
                for (int i = 0; i < seen.Count; i++)
                {
                    if (seen[i].From != first.From || seen[i].To != first.To || Actor(seen[i].Actor).Side != side) continue;
                    who.Add(seen[i].Actor);
                    seen.RemoveAt(i--);
                }
                string change = first.To < 0 ? $"{W.Column(first.From)} → {W.Ui("offField")}" : W.Ui("change", "a", first.From + 1, "b", first.To + 1);
                block.Rows.Add(new UiRow { Ally = side == Side.A, Owner = change, Text = W.Names(who) });
            }
        }

        UiRow Row(BoardStep w)
        {
            var W = Words;
            var now = W.Hidden;
            if (!Planning && Battle.Result == BoardResult.Ongoing) W.Hidden = w.Dark ?? now; // as it was at that moment
            try
            {
                if (w.Secret && Battle.Result == BoardResult.Ongoing && !Planning) return new UiRow { Unknown = true, Speed = "?", Owner = W.Ui("darkOne"), Text = W.Ui("darkHeard") };
                var u = new UiRow
                {
                    Ally = Actor(w.Owner).Side == Side.A, Hot = w == hot, Owner = W.Name(w.Owner), Speed = w.IsCounter ? "↩" : Signed(w.Speed), SpeedTip = w.IsCounter ? W.Query("combat_action_counter") : W.Ui("rowSpeed"),
                    Lost = w.LostTo > 0, Result = w.Result.ToString(), ResultText = W.Result(w.Result), Command = "inspect:" + Key(w)
                };
                u.Text = (w.IsCounter ? W.Query("combat_action_counter") + " " : "") + PlayName(w);
                bool rush = w.Move != null && w.Move.Rush >= 0, push = w.Move != null && w.Move.Push;
                if (rush) u.Notes.Add(Note(W.Ui("charges", "n", W.Name(w.Move.Rush)), "charge", W.Ui("chargeTip", "n", W.Name(w.Move.Rush))));
                else if (!push && w.Target >= 0) u.Text += w.Action.NeedsTarget ? $" → {W.Name(w.Target)}" : w.Action.Ref == MoveRef.Away ? $" · {W.Ui("away", "n", W.Name(w.Target))}" : "";
                if (w.Move != null && w.Move.Blocker >= 0) u.Notes.Add(Note(W.Ui("heldBy", "n", W.Name(w.Move.Blocker)), "warn", W.Ui("heldTip", "n", W.Name(w.Move.Blocker))));
                if (w.Execution) u.Notes.Add(Note(W.Ui("exec"), "exec"));
                if (w.Compare?.Spot != null) u.Text += $" ({W.Part(w.Compare.Spot.Value.Part)})";
                if (w.LostTo > 0) u.Notes.Add(Note(W.Ui("lost"), "warn")); else if (w.Delay > 0) u.Notes.Add(Note(W.Ui("delayed"), "late"));
                if (w.Take != null && w.Hand != null) u.Notes.Add(w.Hand.Fail != null ? Note(HandText(w), "dim") : Note(W.Ui("plusTake", "w", W.Weapon(w.Take))));
                if (w.Hand != null && w.Hand.Drop != null) u.Notes.Add(Note(W.Ui("drops", "w", W.Weapon(w.Hand.Drop)), "warn"));
                if (w.Breaks != null && w.Breaks.Count > 0) u.Notes.Add(Note(W.Ui("breaksN", "n", W.Names(w.Breaks)), "warn"));
                if (w.Stopped) u.Notes.Add(Note(W.Ui("stoppedN", "n", W.Name(w.Target)), "charge"));
                if (w.Throws >= 0) u.Notes.Add(Note(W.Ui("throwsN", "n", W.Name(w.Throws)), "warn"));
                if (w.Subdues >= 0) u.Notes.Add(Note(W.Ui("gOutN", "n", W.Name(w.Subdues)), "warn"));
                if (w.Pins >= 0) u.Notes.Add(Note(W.Ui("gPinsN", "n", W.Name(w.Pins)), "warn"));
                if (w.Frees >= 0) u.Notes.Add(Note(W.Ui("gFreeN", "n", W.Name(w.Frees)), "warn"));
                if (w.Messages != null && !Planning) foreach (var m in w.Messages) u.Messages.Add(W.Message(m));
                if (u.Hot) u.Compare = Compare(w);
                return u;
            }
            finally { W.Hidden = now; }
        }

        /// <summary>What an action did about weapons in hand</summary>
        string HandText(BoardStep w)
        {
            var W = Words;
            var h = w.Hand;
            string Say(string key, BoardWeapon x) { return W.Text(key, "self", W.Name(w.Owner), "weapon", W.Weapon(x)); }
            if (h.Fail != null) return h.Fail == "hand_noMove" ? W.Ui("deniedMove", "w", W.Weapon(w.Take)) : Say(h.Fail, w.Take ?? w.Weapon);
            if (h.Stow != null) return Say("hand_stows", h.Stow);
            if (h.PutDown != null) return Say("hand_putsdown", h.PutDown);
            if (h.Take == null) return $"{W.Query("weapon_pickup")} {W.Weapon(h.PickUp)}: {h.Step}/2";
            return Say("hand_takes", h.Take) + (h.Drop != null ? " · " + Say("hand_drops", h.Drop) : "");
        }

        /* ---------- comparison ---------- */

        static UiCompareLine Line(string left, string verdict, string right, string state = "") { return new UiCompareLine { Left = left, Verdict = verdict, Right = right, State = state }; }

        void MoveLines(UiCompare u, BoardStep w)
        {
            var W = Words;
            var m = w.Move;
            if (m == null) return;
            if (m.Lunge) { u.Lines.Add(Line(W.Ui(w.Action.Charge ? "chargeGo" : "lunge"), "→", $"{W.Column(m.From)} → {W.Column(m.To)}", "good")); return; }
            string left = $"{W.Ui("mov")} +{m.Add}";
            if (m.Blocker >= 0) u.Lines.Add(Line(left, W.Ui("heldBy", "n", W.Name(m.Blocker)), Meter(m.Move, m.Dir, m.From), "bad"));
            else if (m.Dir == 0) u.Lines.Add(Line(left, W.Ui(w.Action.Movement < 0 ? "noRoom" : "inPlace"), W.Column(m.To)));
            else u.Lines.Add(Line(left, m.Move >= m.Need ? W.Ui("atEnd") : W.Ui("more", "n", m.Need - m.Move), Meter(m.Move, m.Dir, m.From), m.Move >= m.Need ? "good" : ""));
        }

        /// <summary>Why an action works or does not</summary>
        UiCompare Compare(BoardStep w)
        {
            var W = Words;
            var u = new UiCompare();
            var c = w.Compare;
            if (c != null && W.Hidden.Contains(w.Target)) { u.Notes.Add(W.Ui(c.Blind ? "darkShot" : "darkOut")); return u; } // no numbers of someone nobody can see
            if (c != null) Attack(u, w, c);
            else if (w.Gain != null) Gain(u, w, w.Gain);
            else if (w.Why != null) u.Notes.Add(W.Message(w.Why));

            if (w.Take != null && w.Hand != null) u.Notes.Add(W.Ui("withTake", "t", HandText(w)));
            if (!string.IsNullOrEmpty(w.CoverTaken)) u.Notes.Add(W.Ui("cvTakes", "c", W.Query("cover_" + w.CoverTaken)));
            if (w.LeavesCover) u.Notes.Add(W.Ui("cvLeaves"));
            return u;
        }
        void Gain(UiCompare u, BoardStep w, StepGain g)
        {
            var W = Words;
            u.Lines.Add(Line(W.Ui("speed", "s", Signed(w.Speed)), "", W.Ui("posG", "v", Signed(g.Posture))));
            if (g.Moved)
            {
                MoveLines(u, w);
                if (w.Target >= 0 && g.DistanceFrom >= 0) u.Lines.Add(Line(W.Ui("distTo", "n", W.Name(w.Target)), $"{g.DistanceFrom} → {g.DistanceTo}", W.Ui(g.DistanceTo <= g.BestRange ? "inR" : "outR", "r", g.BestRange), g.DistanceTo <= g.BestRange ? "good" : "bad"));
                return;
            }
            if (w.Hand != null && w.Action.Hand != HandMove.None) { u.Notes.Add(HandText(w)); return; }
            if (w.Action.Reload && w.Weapon != null) { u.Notes.Add(W.Ui("ammoLine", "a", BoardEngine.AmmoOf(w.Before[w.Owner], w.Weapon), "b", w.Weapon.Magazine)); return; }
            u.Lines.Add(Line(W.Ui("evaG", "a", g.EvasionFrom, "b", g.EvasionTo), "", W.Column(g.Pos)));
            if (w.Aim != null) u.Notes.Add(W.Ui("lockOn", "n", W.Name(w.Target), "m", w.Aim.Move, "e", w.Aim.Evasion));
        }
        void Attack(UiCompare u, BoardStep w, StepCompare c)
        {
            var W = Words;
            var t = w.Before[w.Target];
            string Who(int id, int hp, int posture, int pos) { return $"{W.Ui("hp")} {hp} · {W.Ui("posture")} {posture} · {W.Column(pos)}"; }
            u.Lines.Add(new UiCompareLine { Left = W.Name(w.Owner), LeftNote = Who(w.Owner, c.SelfHp, c.SelfPosture, c.SelfPos), Verdict = W.Ui("speed", "s", Signed(w.Speed)), Right = W.Name(w.Target), RightNote = Who(w.Target, c.TargetHp, c.TargetPosture, c.TargetPos) });

            bool near = c.Distance < c.Closest, far = near || c.Unseen || c.Distance > c.Reach, miss = !c.CannotEvade && c.Evasion > c.Tracking;
            u.Lines.Add(Line($"{W.Ui("range")} {(c.Closest > 0 ? c.Closest + "–" : "")}{c.Reach}", W.Ui(c.Unseen ? "unseen" : near ? "near" : far ? "short" : "reach"), $"{W.Ui("dist")} {c.Distance}", far ? "bad" : "good"));
            MoveLines(u, w);

            double bonus = c.Aimed ? 0 : c.Tracking - c.TrackingBase;
            var track = Line($"{W.Ui("track")} {BoardWords.Number(c.Tracking)}", W.Ui(miss ? "evade" : c.CannotEvade ? "cant" : "conn"), $"{W.Ui("mov")} {BoardWords.Number(c.VsMove)} + {W.Ui("evasion")} {BoardWords.Number(c.VsEvasion)}", far ? "off" : miss ? "bad" : "good");
            if (bonus != 0 && w.Previous != null) track.LeftNote = $"{BoardWords.Number(c.TrackingBase)} {W.Ui("prevAct", "v", Signed(bonus), "a", W.Query(w.Previous.Action.ID))}";
            track.RightNote = c.Rush > 0 ? W.Ui("charging", "n", c.Rush) : c.Ignored > 0 ? W.Ui("ignored", "n", c.Ignored) : "";
            u.Lines.Add(track);

            string off = far || miss ? "off" : null;
            if (c.Execution) u.Lines.Add(Line(W.Ui("isExec"), "", "", off ?? "exec"));
            if (c.Grip > 0) u.Lines.Add(Line($"{W.Ui("gRow")} −{c.Grip}", w.Subdues >= 0 ? W.Ui("gSub") : w.Pins >= 0 ? W.Ui("gPins") : "", $"{W.Ui("posture")} {(w.GripFrom >= 0 ? $"{w.GripFrom} → {w.GripTo}" : c.TargetPosture.ToString())}", off ?? ""));

            double damage = c.Damage;
            if (c.Cover != null)
            {
                var v = c.Cover;
                var line = Line($"{W.Ui("dmg")} {BoardWords.Number(v.From)}", v.How == "pierce" ? W.Ui("pierce") : v.How == "reduce" ? "→ " + BoardWords.Number(v.To) : W.Result(StepResult.Blocked), W.Ui("cvT"), off ?? (v.How == "block" ? "bad" : "good"));
                line.RightNote = $"{W.Query("cover_" + v.Terrain.ID)} {BoardWords.Number(v.Terrain.Integrity)}";
                u.Lines.Add(line);
                damage = v.To;
            }
            var worn = new List<string>();
            double thickest = 0;
            foreach (var i in t.Worn) { worn.Add($"{W.Armor(i)} {BoardWords.Number(i.Integrity)}"); thickest = Math.Max(thickest, i.Integrity); }
            if (damage > 0)
            {
                string left = $"{W.Ui("dmg")} {BoardWords.Number(damage)}";
                if (c.Spot != null)
                {
                    var p = c.Spot.Value;
                    var line = Line(left, p.Armor == null ? W.Ui("bare") : p.How == "pierce" ? W.Ui("pierce") : p.How == "reduce" ? "→ " + BoardWords.Number(p.Damage) : W.Result(StepResult.Blocked), $"{W.Ui("aimFor")}: {W.Part(p.Part)}", off ?? (p.Damage >= 1 ? "good" : "bad"));
                    line.RightNote = p.Armor != null ? $"{W.Armor(p.Armor)} {BoardWords.Number(p.Armor.Integrity)}" : W.Ui("noArmor");
                    u.Lines.Add(line);
                }
                else
                {
                    var line = Line(left, W.Ui(worn.Count == 0 ? "bare" : damage >= thickest ? "pierce" : "maybe"), W.Ui("armor"), off ?? (damage >= thickest ? "good" : "bad"));
                    line.RightNote = worn.Count > 0 ? string.Join(" · ", worn) : W.Ui("noArmor");
                    u.Lines.Add(line);
                    if (worn.Count > 0 && off == null) u.Notes.Add(W.Ui("randpart"));
                }
                if (c.Steady < 1) u.Notes.Add(W.Ui("firmN", "n", Math.Round(100 - 100 * c.Steady)));
                if (c.Tough < 1) u.Notes.Add(W.Ui("toughs", "n", Math.Round(100 - 100 * c.Tough)));
            }
            if (c.Extra != null && c.Extra.Count > 0)
            {
                var also = new List<string>();
                foreach (var x in c.Extra) also.Add($"{W.Query(x.ID)} {BoardWords.Number(x.Damage)}");
                u.Notes.Add(W.Ui("alsoHits", "l", string.Join(", ", also)));
            }
            if (t.Mount >= 0 && c.Spot == null) u.Notes.Add(W.Ui("mountHit", "n", Math.Round(100 * Engine.Rules.MountHitChance)));
            if (c.Charge) { u.Notes.Add(W.Ui("weighs", "a", Actor(w.Owner).Weight, "b", t.Weight)); u.Notes.Add(W.Ui("proneIf")); }
            if (w.Why != null && w.Why.Key == "path_blocked") u.Notes.Add(W.Message(w.Why));
            if (c.InGrapple) u.Notes.Add(W.Ui("stuck"));
            if (c.AimLost) u.Notes.Add(W.Ui("aimGone"));
            if (c.MoveStopped) u.Notes.Add(W.Ui("pinned"));
            if (c.BrokeAim) u.Notes.Add(W.Ui("aimBroke"));
            if (c.BrokeReload) u.Notes.Add(W.Ui("reloadBroke"));
        }

        /* ---------- battlefield ---------- */

        /// <summary>Everybody at the highlighted action's moment, or when the selected slot starts, so it answers "where is everyone when this happens"</summary>
        void Field(BoardScreen s)
        {
            var W = Words;
            var b = Battle;
            var w = hot;
            // who is out of view at this moment
            var fog = Planning ? W.Hidden : b.Result != BoardResult.Ongoing ? new List<int>() : w != null ? w.Dark ?? new List<int>() : W.Hidden;
            bool choosing = Planning && focus >= 0 && plan.HasCursor;
            var all = w != null ? w.After : choosing ? StartOf(PlanRound(), plan.CursorSlot) : b.Actors; // choosing an action: where everybody is when it starts
            var now = At(all);
            var me = choosing ? StateAt(PlanRound(), plan.CursorOwner, plan.CursorSlot) : null;

            s.FieldTitle = W.Ui("battlefield");
            s.FieldNotes.Add(Note(W.Ui("perCol", "n", b.Field.Distance)));
            if (b.Field.Sight >= 0) s.FieldNotes.Add(Note(W.Ui("sightN", "n", b.Field.Sight), "dim", W.Ui("sightTip")));
            s.FieldInfo = w != null ? (w.IsExtra ? W.Ui("ex") + ": " : "") + W.Ui("fStep", "n", W.Nth(w.Slot + 1), "w", $"{W.Name(w.Owner)} {ActionName(w.Action, w.Weapon, w.Order.Zone)}") : W.Ui(Planning ? choosing ? "fPick" : "fStart" : "fEnd");
            if (w != null && w.IsExtra) s.FieldInfo = $"{W.Ui("ex")}: {W.Name(w.Owner)} {ActionName(w.Action, w.Weapon, w.Order.Zone)}";

            int from = -1, range = 0, closest = 0; // what can be reached from where
            if (w != null && w.Compare != null) { from = w.Before[w.Owner].Pos; range = w.Compare.Reach; closest = w.Compare.Closest; }
            else if (choosing) { from = me.A.Pos; range = Engine.BestRange(b, Actor(plan.CursorOwner)); }

            for (int i = 0; i < b.Field.Columns; i++)
            {
                var c = new UiColumn { Name = $"{i + 1}", Dark = !Engine.LitAt(now, i) };
                int away = Math.Abs(i - from);
                if (from >= 0)
                {
                    c.Blind = !BoardEngine.Sees(b, from, i);
                    c.InRange = !(c.Blind && range > 1) && away <= range && away >= closest;
                    c.Note = c.Blind ? W.Ui("unseen") : W.Ui("d", "d", away);
                }
                if (c.Dark) c.Terrain.Add(Note(W.Ui("darkCol"), "dim", W.Ui("darkTip")));
                foreach (var x in BoardEngine.TerrainAt(b, i)) c.Terrain.Add(Terrain(x));
                if (choosing && me.With.Count == 0 && !me.A.Pinned && away == 1) c.Command = "zone:move_to_zone:" + i;
                s.Columns.Add(c);
            }

            foreach (var a in all)
            {
                if (a.Rider >= 0 || a.Escaped || fog.Contains(a.Index) || a.Pos < 0 || a.Pos >= b.Field.Columns) continue;
                s.Columns[a.Pos].Tokens.Add(Token(a, all, false));
                int ghost = w != null ? (w.Owner == a.Index ? w.Before[a.Index].Pos : a.Pos) : Planning ? shown.Final[a.Index].Escaped ? a.Pos : shown.Final[a.Index].Pos : a.Pos; // where it came from or will end up
                if (ghost != a.Pos && ghost >= 0 && ghost < b.Field.Columns) s.Columns[ghost].Tokens.Add(Token(a, all, true));
            }
            foreach (int id in fog)
            {
                int pos = all[id].Pos;
                if (pos < 0 || pos >= b.Field.Columns) continue;
                UiToken unknown = null; // one token for everything in a dark column
                foreach (var t in s.Columns[pos].Tokens) if (t.Unknown) unknown = t;
                if (unknown == null) s.Columns[pos].Tokens.Add(unknown = new UiToken { Id = id, Unknown = true, Letter = "?", Name = W.Ui("darkOne"), Command = Planning ? "target:" + id : "" });
                if (id == plan.Target) { unknown.Targeted = Planning; if (Planning) unknown.Command = "target:" + id; }
            }
            foreach (var a in all) foreach (var d in a.Dropped) if (d.Pos >= 0 && d.Pos < b.Field.Columns) s.Columns[d.Pos].Ground.Add(W.Weapon(d.Weapon));
        }
        UiNote Terrain(BoardTerrain x)
        {
            var W = Words;
            string name = W.Query("cover_" + x.ID);
            var tips = new List<string>();
            if (x.Integrity > 0) tips.Add(W.Ui("cvTip", "c", name, "i", x.Integrity, "r", x.Reduce));
            if (x.Slow) tips.Add(W.Ui("roughTip"));
            if (x.Blocks) tips.Add(W.Ui("blockTip"));
            if (x.Light) tips.Add(W.Ui("lampTip"));
            return Note(name, x.Integrity > 0 ? "cover" : x.Slow ? "warn" : x.Light ? "late" : "dim", string.Join("\n", tips));
        }
        UiToken Token(BoardActor a, BoardActor[] all, bool ghost)
        {
            var W = Words;
            string name = W.Name(a.Index);
            var u = new UiToken { Id = a.Index, Name = name, Letter = name.Length > 0 ? name.Substring(0, 1) : "", Ally = a.Side == Side.A, Down = !a.CanAct, Ghost = ghost };
            int target = hot != null ? (hot.Action.NeedsTarget || hot.Action.Ref == MoveRef.Away ? hot.Target : -1) : Planning ? plan.Target : -1;
            u.Selected = a.Index == (hot != null ? hot.Owner : focus);
            u.Targeted = a.Index == target;
            if (ghost) return u;
            u.InGrapple = BoardEngine.InGrapple(all, a);
            u.Pinned = a.Pinned;
            u.Cover = a.Cover;
            u.Alone = alone.Contains(a.Index);
            u.Move = a.Move;
            u.Lean = a.Move > 0 ? a.Dir : 0;
            u.Evasion = (int)Math.Max(0, a.Evasion);
            if (Planning && Actor(a.Index).CanAct) u.Command = (a.Side == Side.A ? "ally:" : "target:") + a.Index;
            return u;
        }
    }
}
