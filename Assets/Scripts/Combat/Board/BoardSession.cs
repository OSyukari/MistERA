using System;
using System.Collections.Generic;

namespace CombatBoard
{
    /// <summary>
    /// One player at one battle: what is selected, planned and pointed at. Shared by the Unity canvas and the web page (Tools/CombatWeb).<br/>
    /// Do takes the Command of whatever was clicked, Hover the one the pointer is on, View returns everything to draw.
    /// </summary>
    public partial class BoardSession
    {
        public readonly BoardEngine Engine;
        public readonly BoardPlanner Planner;
        public readonly BoardBattle Battle;
        public readonly BoardWords Words;
        /// <summary>A round was played for real, or fleeing enemies were let go (null). Damage goes back to the characters here</summary>
        public Action<BoardRound> OnPlayed = null;

        PartyPlan plan, hover, lastPlan;
        readonly List<PartyPlan> undo = new List<PartyPlan>();
        /// <summary>Character whose menu is open, -1 = none</summary>
        int focus = -1;
        /// <summary>Row of the action order that is open while no menu is</summary>
        string inspect = null;
        /// <summary>Weapon to take along with the next action, right after a move</summary>
        BoardWeapon arm = null;
        /// <summary>Delay chosen for an action before picking it</summary>
        BoardAction waitAction = null;
        BoardWeapon waitWeapon = null;
        int waitBy = 0;
        /// <summary>Body part for the next attack in a grapple, null = the weakest</summary>
        string part = null;
        /// <summary>The round just played, null while planning</summary>
        BoardRound played = null;
        string note = "";
        /// <summary>Options in the order they were listed, for the number keys</summary>
        readonly List<string> keys = new List<string>();

        public BoardSession(BoardEngine engine, BoardPlanner planner, BoardBattle battle, BoardWords words)
        {
            Engine = engine; Planner = planner; Battle = battle; Words = words;
            if (!battle.Started && battle.Result == BoardResult.Ongoing) engine.StartRound(battle);
            Begin(-1);
        }

        public bool Planning { get { return Battle.Started && Battle.Result == BoardResult.Ongoing; } }
        BoardActor Actor(int id) { return Battle.Actors[id]; }

        void Begin(int target)
        {
            if (target < 0 || !Actor(target).CanAct)
            {
                target = -1;
                foreach (var a in Battle.Actors) if (a.Side == Side.B && a.CanAct) { target = a.Index; break; }
            }
            SetPlan(Planner.Deselect(Planner.Fresh(Battle, target)));
            undo.Clear();
            hover = null; played = null; inspect = null;
            focus = -1;
            arm = null; waitAction = null; part = null;
        }

        /* ---------- commands ---------- */

        /// <summary>Do what a button stands for. False if it does nothing right now</summary>
        public bool Do(string command)
        {
            var c = command.Split(':');
            hover = null;
            switch (c[0])
            {
                case "go": return Go();
                case "resolve": return Resolve();
                case "inspect": return Inspect(command.Substring(8));
                case "back": Close(); return true;
            }
            if (!Planning) return false;
            int id = c.Length > 1 && int.TryParse(c[1], out int n) ? n : -1;
            switch (c[0])
            {
                case "slot": Open(id, int.Parse(c[2])); return true;
                case "ally": Open(id, FirstOpen(id)); return true;
                case "target": Commit(Planner.SetTarget(plan, id), false); return true;
                case "more": Commit(Planner.AddSlot(Battle, plan, id), false); return true;
                case "less": Commit(Planner.RemoveSlot(Battle, plan, id), false); return true;
                case "clear": Commit(c.Length > 2 ? Planner.Clear(plan, id, int.Parse(c[2])) : plan.HasCursor ? Planner.Clear(plan, plan.CursorOwner, plan.CursorSlot) : plan, false); return true;
                case "auto": CommitAndClose(Planner.Auto(Battle, plan)); return true;
                case "copy": CommitAndClose(Planner.Copy(Battle, plan)); return true;
                case "repeat": CommitAndClose(Planner.Repeat(Battle, plan, lastPlan)); return true;
                case "undo": return Undo();
                case "part": SetPart(c[1]); return true;
                case "armtake": var w = WeaponAt(c[1]); arm = arm == w ? null : w; return true;
                case "wait": Wait(c); return true;
                case "delay":
                    var delayed = Planner.Delay(Battle, plan, id, int.Parse(c[2]), c[3] == "1");
                    if (delayed == plan) return false;
                    inspect = Key(id, int.Parse(c[2]), false);
                    Commit(delayed, false); // the open menu stays as it is
                    return true;
                default:
                    var p = Applied(c);
                    if (p == null || p == plan) return false;
                    // the order keeps showing the action just chosen while this character has open slots. After the last one everything folds
                    inspect = p.HasCursor ? Key(plan.CursorOwner, plan.CursorSlot, false) : null;
                    Commit(p, true);
                    return true;
            }
        }

        /// <summary>Show what this command would lead to. null or empty = the pointer left. True if the picture changed</summary>
        public bool Hover(string command)
        {
            var before = hover;
            hover = null;
            if (Planning && !string.IsNullOrEmpty(command))
            {
                var c = command.Split(':');
                if (c[0] == "copy") hover = Planner.Copy(Battle, plan);
                else if (c[0] == "repeat") hover = Planner.Repeat(Battle, plan, lastPlan);
                else if (c[0] == "delay") hover = Planner.Delay(Battle, plan, int.Parse(c[1]), int.Parse(c[2]), c[3] == "1");
                else hover = Applied(c);
                if (hover == plan) hover = null;
            }
            return hover != before;
        }

        /// <summary>Number keys 1 to 9: the option with that number. all = put it into every open slot</summary>
        public bool PressNumber(int number, bool all)
        {
            if (focus < 0 || number < 1 || number > keys.Count || keys[number - 1] == "") return false;
            string command = keys[number - 1];
            return Do(all ? "fill" + command.Substring(3) : command);
        }

        /// <summary>The plan with an action of the open menu put in, null if this is no such command</summary>
        PartyPlan Applied(string[] c)
        {
            if (!plan.HasCursor) return null;
            switch (c[0])
            {
                case "act": return Waited(Engine.Rules.Action(c[1]), WeaponAt(c[2]));
                case "hand": return Planner.Queue(Battle, plan, Engine.Rules.Action(c[1]), 0, WeaponAt(c[2]));
                case "zone": return Planner.Queue(Battle, plan, Engine.Rules.Action(c[1]), int.Parse(c[2]), null, TakeAlong());
                case "fill":
                    var act = Engine.Rules.Action(c[1]);
                    var p = Planner.Fill(Battle, plan, act, WeaponAt(c[2]), TakeAlong());
                    if (p != plan && part != null) for (int i = 0; i < p.Slots[plan.CursorOwner].Count; i++) if (p.Get(plan.CursorOwner, i)?.Action == act) p = Planner.SetPart(p, plan.CursorOwner, i, part);
                    return p;
                default: return null;
            }
        }
        /// <summary>This action in the selected slot, with the delay and body part already chosen for it</summary>
        PartyPlan Waited(BoardAction act, BoardWeapon w)
        {
            int id = plan.CursorOwner, slot = plan.CursorSlot;
            var p = Planner.Queue(Battle, plan, act, 0, w, TakeAlong());
            if (p == plan) return plan;
            if (slot != PartyPlan.ExtraSlot && waitAction == act && waitWeapon == w) p = Planner.SetDelay(p, id, slot, waitBy);
            if (part != null) p = Planner.SetPart(p, id, slot, part);
            return p;
        }
        BoardWeapon WeaponAt(string index) { return int.TryParse(index, out int i) && i >= 0 && plan.HasCursor && i < Actor(plan.CursorOwner).Weapons.Count ? Actor(plan.CursorOwner).Weapons[i] : null; }
        BoardWeapon TakeAlong() { return arm != null && plan.HasCursor && StateAt(PlanRound(), plan.CursorOwner, plan.CursorSlot).A.Moved ? arm : null; }

        void Commit(PartyPlan p, bool follow)
        {
            if (p == plan) return;
            bool same = plan.HasCursor && p.HasCursor && plan.CursorOwner == p.CursorOwner && plan.CursorSlot == p.CursorSlot; // e.g. only the target changed
            undo.Add(plan);
            note = p.Trimmed ? Words.Ui("trimmed") : "";
            if (!follow && focus < 0) p = Planner.Deselect(p);
            if (!same) { arm = null; waitAction = null; part = null; }
            focus = p.HasCursor ? p.CursorOwner : -1; // the open menu always belongs to the selected slot
            SetPlan(p);
        }
        void CommitAndClose(PartyPlan p)
        {
            inspect = null;
            if (p != plan) Commit(Planner.Deselect(p), true); else Close();
        }
        void SetPlan(PartyPlan p) { plan = p; planRound = null; }

        int FirstOpen(int id)
        {
            var s = plan.Slots[id];
            for (int i = 0; i < s.Count; i++) if (s[i] == null) return i;
            return 0;
        }
        void Open(int id, int slot)
        {
            if (!plan.Slots.ContainsKey(id)) return;
            var p = Planner.Select(plan, id, slot);
            var o = p.Get(id, slot);
            if (o != null && o.Target >= 0) p.Target = o.Target; // the new plan is not in use yet
            arm = o?.Take;
            waitAction = o != null && o.Delay > 0 ? o.Action : null;
            waitWeapon = o?.Weapon;
            waitBy = o != null ? o.Delay : 0;
            part = o != null && o.Part != BoardEngine.WeakSpot && o.Part != "" ? o.Part : null;
            focus = id;
            inspect = null;
            SetPlan(p);
        }
        void Close()
        {
            focus = -1;
            inspect = null;
            SetPlan(Planner.Deselect(plan));
        }
        bool Undo()
        {
            if (undo.Count == 0) return false;
            var p = undo[undo.Count - 1];
            undo.RemoveAt(undo.Count - 1);
            focus = p.HasCursor ? p.CursorOwner : -1;
            inspect = null; arm = null; waitAction = null; part = null; note = "";
            SetPlan(p);
            return true;
        }
        bool Inspect(string key)
        {
            if (focus >= 0) Close();
            inspect = inspect == key ? null : key;
            return true;
        }
        /// <summary>Changes the planned attack at once, or applies to the one chosen next for this slot</summary>
        void SetPart(string name)
        {
            part = name == BoardEngine.WeakSpot ? null : name;
            if (plan.HasCursor && plan.Get(plan.CursorOwner, plan.CursorSlot) != null) { var keep = part; Commit(Planner.SetPart(plan, plan.CursorOwner, plan.CursorSlot, name), false); part = keep; }
        }
        /// <summary>One place earlier or later for an action that is not picked yet</summary>
        void Wait(string[] c)
        {
            if (!plan.HasCursor || plan.CursorSlot == PartyPlan.ExtraSlot) return;
            var act = Engine.Rules.Action(c[1]);
            var w = WeaponAt(c[2]);
            var s = Planner.DelaysOf(Battle, Planner.Preview(Battle, Waited(act, w), false), plan.CursorOwner, plan.CursorSlot);
            int to = s == null ? -1 : c[3] == "1" ? s.Down : s.Up;
            if (to < 0) return;
            waitAction = act; waitWeapon = w; waitBy = to;
            hover = Waited(act, w);
        }

        bool Go()
        {
            if (Battle.Result != BoardResult.Ongoing) return false;
            if (!Battle.Started)
            {
                int target = plan.Target;
                Engine.StartRound(Battle);
                note = "";
                Begin(target);
                return true;
            }
            lastPlan = plan;
            var round = Engine.Simulate(Battle, Battle.EnemyPlan, plan.Orders(), plan.ExtraOrders(), false, true);
            Finished(round);
            return true;
        }
        bool Resolve()
        {
            if (!BoardEngine.CanResolve(Battle)) return false;
            var round = played ?? new BoardRound { Start = BoardBattle.Snapshot(Battle.Actors) };
            BoardEngine.LetFlee(Battle);
            round.Final = BoardBattle.Snapshot(Battle.Actors);
            Finished(round);
            return true;
        }
        void Finished(BoardRound round)
        {
            Close();
            note = "";
            played = round;
            OnPlayed?.Invoke(round);
        }

        /* ---------- where everybody is when a slot starts ---------- */

        BoardRound planRound = null;
        /// <summary>Preview of the plan as it is, without what the pointer is on</summary>
        BoardRound PlanRound() { return planRound ?? (planRound = Planner.Preview(Battle, plan, true)); }

        /// <summary>A character at one moment</summary>
        class Moment
        {
            /// <summary>A copy, safe to change</summary>
            public BoardActor A;
            /// <summary>Everyone in the same grapple</summary>
            public List<int> With;
            /// <summary>First round: the other hand can still start with any one-handed weapon</summary>
            public bool Free = false;
        }
        static Moment MomentOf(BoardActor[] all, int id) { return new Moment { A = all[id].Clone(), With = BoardEngine.Grapplers(all, id) }; }

        BoardBattle At(BoardActor[] actors)
        {
            var b = Battle.Copy();
            b.Actors = actors;
            return b;
        }
        /// <summary>Last action of the slots before this one, null if there is none</summary>
        static BoardStep LastBefore(BoardRound r, int slot)
        {
            BoardStep last = null;
            foreach (var w in r.Steps) if (!w.IsExtra && w.Slot < slot) last = w;
            return last;
        }
        /// <summary>A character when the selected slot starts: every lower slot has been played by then</summary>
        Moment StateAt(BoardRound r, int id, int slot)
        {
            var w = LastBefore(r, slot);
            var all = w != null ? w.After : Battle.Actors;
            var m = MomentOf(all, id);
            Engine.Settle(At(all), m.A);
            if (m.A.Reloading) { m.A.Ammo = m.A.Weapon.Magazine; m.A.Reloading = false; } // done by the time this slot starts, unless interrupted
            if (Actor(id).Hands != null) return m;

            // first round: whatever is used first is already in hand
            var early = new List<BoardOrder>();
            if (plan.Slots.TryGetValue(id, out var slots)) for (int i = 0; i < slot && i < slots.Count; i++) if (slots[i] != null) early.Add(slots[i]);
            bool swaps = false;
            var used = new List<BoardWeapon>();
            foreach (var o in early)
            {
                if (o.Action.Hand != HandMove.None || o.Take != null) swaps = true;
                if (!o.Action.UsesWeapon) continue;
                var x = BoardEngine.WeaponFor(Actor(id), o.Action, o.Weapon);
                if (!used.Contains(x)) used.Add(x);
            }
            if (!swaps && used.Count == 0) m.A.Hands = null;
            else if (!swaps && slot != PartyPlan.ExtraSlot && used.Count == 1 && used[0].Hands == 1 && BoardEngine.LightOf(Actor(id)) == null)
            {
                m.A.Hands = new List<BoardWeapon> { used[0] };
                m.Free = true;
            }
            return m;
        }
        /// <summary>Every situation an action in this slot could find when its turn comes, depending on how much it is delayed</summary>
        List<BoardBattle> Moments(BoardRound r, int id, int slot)
        {
            var l = new List<BoardBattle>();
            var w = LastBefore(r, slot);
            l.Add(w != null ? At(w.After) : Battle);
            foreach (var x in r.Steps) if (!x.IsExtra && x.Slot == slot && x.Owner != id) l.Add(At(x.After));
            return l;
        }

        static string Key(int owner, int slot, bool counter) { return $"{owner}|{slot}|{(counter ? "c" : "")}"; }
        static string Key(BoardStep w) { return Key(w.Owner, w.IsExtra ? PartyPlan.ExtraSlot : w.Slot, w.IsCounter); }
    }
}
