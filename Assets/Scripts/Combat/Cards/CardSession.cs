using System;
using System.Collections.Generic;

namespace CardCombat
{
    /// <summary>
    /// The player's side of a card fight: which ally and step is shown, which card is chosen, planning, undo, playing the round. No rules in here.<br/>
    /// Do and Hover take the commands of a CardScreen. CardSession.View.cs fills that in
    /// </summary>
    public partial class CardSession
    {
        readonly CardEngine E;
        readonly CardPlanner P;
        readonly CardBattle b;
        readonly CardWords W;
        /// <summary>Called after every step that was played, and after the end of a round</summary>
        public Action OnPlayed = null;

        /// <summary>The ally whose cards are shown, -1 = nobody, and the step they are planned for, counted from the next one</summary>
        int focus = -1, slot = 0;

        /// <summary>The chosen card</summary>
        class Choice
        {
            public int Card;
            /// <summary>Waiting for the second card to discard</summary>
            public bool Picking = false;
            public int Extra = -1;
            /// <summary>Used up for a move, although it is no Move card</summary>
            public bool Move = false;
            public bool Trade = false;
        }
        Choice sel = null;
        /// <summary>Searching with a discard: false until the button is pressed, then the card to discard</summary>
        bool searching = false;
        int searchCard = -1;
        /// <summary>Card of the extra deck that waits for a discard</summary>
        char swapIn = CardKind.None;
        /// <summary>Command under the pointer</summary>
        string hovered = "";

        class Before
        {
            public CardFighter[] Fighters;
            public int Log, Focus, Slot;
        }
        /// <summary>States before each choice since the last step that was played</summary>
        readonly List<Before> undo = new List<Before>();

        public CardSession(CardEngine engine, CardBattle battle, CardWords words)
        {
            E = engine;
            P = new CardPlanner(engine);
            b = battle;
            W = words;
            FocusFirst();
        }

        /// <summary>The player can plan: the fight goes on and no new target has to be picked</summary>
        bool Planning { get { return b.Result == CardResult.Ongoing && b.Retarget == null; } }
        CardFighter Focused { get { return focus < 0 ? null : b.Fighters[focus]; } }
        /// <summary>The battle at the start of the step shown</summary>
        CardBattle Shown() { return focus < 0 || !Planning ? b : P.StateAt(b, focus, slot); }

        #region focus

        static int OpenSlot(CardFighter f)
        {
            for (int i = 0; i < f.Plans.Count; i++) if (f.Plans[i] == null) return i;
            return f.Plans.Count;
        }
        void Focus(CardFighter f, int step) { focus = f.Index; slot = step; }
        void FocusFirst()
        {
            foreach (var f in b.Fighters) if (f.Side == 0 && f.Able) { Focus(f, OpenSlot(f)); return; }
            slot = 0;
        }
        void FocusAfterStep()
        {
            if (focus >= 0 && Focused.Able) slot = OpenSlot(Focused);
            else FocusFirst();
        }
        void ClearChoice()
        {
            sel = null;
            searching = false;
            searchCard = -1;
            swapIn = CardKind.None;
            hovered = "";
        }

        #endregion
        #region planning

        void Keep()
        {
            var x = new Before { Fighters = new CardFighter[b.Fighters.Length], Log = b.Log.Count, Focus = focus, Slot = slot };
            for (int i = 0; i < x.Fighters.Length; i++) x.Fighters[i] = b.Fighters[i].Clone();
            undo.Add(x);
        }
        void Undo()
        {
            if (undo.Count == 0 || !Planning) return;
            var x = undo[undo.Count - 1];
            undo.RemoveAt(undo.Count - 1);
            b.Fighters = x.Fighters;
            b.Log.RemoveRange(x.Log, b.Log.Count - x.Log);
            focus = x.Focus;
            slot = x.Slot;
            ClearChoice();
        }

        /// <summary>The chosen card used like this. st: the battle at the start of the step shown</summary>
        CardPlan PlanFor(CardBattle st, CardUse use, int target = -1, int dir = 0)
        {
            var c = st.Fighters[focus].Find(sel.Card);
            return new CardPlan { Use = use, Card = sel.Card, Kind = c == null ? CardKind.None : c.Kind, Target = target, Dir = dir, Extra = sel.Extra, Trade = use == CardUse.Attack && sel.Trade };
        }
        bool Fine(CardBattle st, CardPlan p)
        {
            if (sel == null || sel.Picking || st.Fighters[focus].Find(sel.Card) == null) return false;
            return (p.Use == CardUse.Move ? sel.Move || p.Kind == CardKind.Move : !sel.Move) && E.Why(st, st.Fighters[focus], p) == CardWhy.None;
        }
        void Play(CardUse use, int target = -1, int dir = 0)
        {
            if (sel == null) return;
            var st = Shown();
            var p = PlanFor(st, use, target, dir);
            if (Fine(st, p)) Commit(p);
        }
        void Commit(CardPlan p)
        {
            Keep();
            var f = Focused;
            while (f.Plans.Count <= slot) f.Plans.Add(null);
            f.Plans[slot] = p;
            if (slot == 0) f.Plan = null;
            ClearChoice();
            var after = P.StateAt(b, focus, slot + 1).Fighters[focus];
            if (after.Able && (after.Hand.Count > 0 || after.Search != CardSearchState.None)) slot++;
        }

        void Suggest()
        {
            Keep();
            P.Auto(b, true);
            foreach (var f in b.Fighters)
            {
                if (f.Side != 0 || f.Plan == null) continue;
                f.Plan.Kind = f.Find(f.Plan.Card).Kind;
                if (f.Plans.Count == 0) f.Plans.Add(null);
                f.Plans[0] = f.Plan;
                f.Plan = null;
            }
            ClearChoice();
        }

        bool CanSearch(CardFighter f)
        {
            foreach (char k in E.R.Search) if (E.CanSearch(f, k)) return true;
            return false;
        }
        /// <summary>In the next step a search happens at once, later ones are planned together with the step before</summary>
        void Search(char kind)
        {
            var f = Focused;
            var at = Shown().Fighters[focus];
            if (!E.CanSearch(at, kind) || at.Search == CardSearchState.Pay && at.Find(searchCard) == null) return;
            Keep();
            if (slot == 0) E.Search(b, f, kind, searchCard);
            else SetSearch(f, new CardSearch(kind, searchCard));
            ClearChoice();
        }
        /// <summary>Plans are replaced, not changed: copies of the battle share them</summary>
        void SetSearch(CardFighter f, CardSearch s)
        {
            var p = f.Plans[slot - 1].Clone();
            p.Search = s;
            f.Plans[slot - 1] = p;
        }

        void ClickCard(int id)
        {
            var f = Focused;
            if (Shown().Fighters[focus].Find(id) == null) return;
            if (swapIn != CardKind.None)
            {
                Keep();
                if (!E.Swap(b, f, swapIn, id)) undo.RemoveAt(undo.Count - 1); // a card that only comes later cannot pay for it
                swapIn = CardKind.None;
            }
            else if (searching) searchCard = id;
            else if (sel != null && sel.Picking) { if (id != sel.Card) { sel.Extra = id; sel.Picking = false; } }
            else sel = sel != null && sel.Card == id ? null : new Choice { Card = id };
        }

        #endregion
        #region playing

        /// <summary>Has not planned anything further</summary>
        static bool Open(CardFighter f)
        {
            foreach (var p in f.Plans) if (p != null && p.Use != CardUse.Pass) return false;
            return true;
        }

        /// <summary>Everything that is planned, or the end of the round. Stops for a new target, a search nobody planned, and new combo cards</summary>
        void PlayRound()
        {
            ClearChoice();
            undo.Clear();
            if (CardEngine.Done(b))
            {
                E.EndRound(b);
                FocusFirst();
                OnPlayed?.Invoke();
                return;
            }
            for (int i = 0; i < 20 && Planning && !CardEngine.Done(b); i++)
            {
                int combos = b.Combos;
                E.Resolve(b);
                OnPlayed?.Invoke();
                if (!Planning) return;
                bool stop = false;
                foreach (var f in b.Fighters)
                {
                    if (f.Side != 0 || !f.Able) continue;
                    if (CanSearch(f) && (f.Search == CardSearchState.Free || Open(f))) { Focus(f, 0); return; }
                    if (b.Combos > combos && Open(f)) stop = true;
                }
                if (stop) break;
            }
            FocusAfterStep();
        }

        void PickTarget(int target)
        {
            if (!E.Retarget(b, target)) return;
            ClearChoice();
            if (Planning) FocusAfterStep();
            OnPlayed?.Invoke();
        }

        #endregion
        #region commands

        static void Split(string command, out string word, out string rest)
        {
            int end = command.IndexOf(':');
            word = end < 0 ? command : command.Substring(0, end);
            rest = end < 0 ? "" : command.Substring(end + 1);
        }

        public void Do(string command)
        {
            Split(command, out string word, out string rest);
            int.TryParse(rest, out int n);
            hovered = "";
            if (b.Result != CardResult.Ongoing) return;
            if (b.Retarget != null) { if (word == "foe") PickTarget(n); return; }
            var f = Focused;
            switch (word)
            {
                case "back": ClearChoice(); return;
                case "undo": Undo(); return;
                case "auto": Suggest(); return;
                case "go": PlayRound(); return;
                case "resolve":
                    if (!E.ResolveCombat(b)) return;
                    undo.Clear();
                    ClearChoice();
                    OnPlayed?.Invoke();
                    return;
                case "clearall":
                    Keep();
                    foreach (var x in b.Fighters) if (x.Side == 0) { x.Plans.Clear(); x.Plan = null; }
                    ClearChoice();
                    return;
                case "focus":
                    if (n == focus || b.Fighters[n].Side != 0 || !b.Fighters[n].Up) return;
                    Focus(b.Fighters[n], 0);
                    ClearChoice();
                    return;
                case "slot": // ally, step
                    Split(rest, out string ally, out string step);
                    focus = int.Parse(ally);
                    slot = int.Parse(step);
                    ClearChoice();
                    return;
                case "step":
                    if (f == null) FocusFirst();
                    if (focus >= 0) slot = n;
                    ClearChoice();
                    return;
            }
            if (f == null) return;
            switch (word)
            {
                case "card": ClickCard(n); return;
                case "foe": Play(CardUse.Attack, target: n); return;
                case "col": Play(CardUse.Move, dir: n - Shown().Fighters[focus].Pos); return;
                case "use": Play((CardUse)Enum.Parse(typeof(CardUse), rest)); return;
                case "pass": Commit(new CardPlan { Use = CardUse.Pass }); return;
                case "clear":
                    if (slot >= f.Plans.Count || f.Plans[slot] == null) return;
                    Keep();
                    f.Plans[slot] = null;
                    ClearChoice();
                    return;
                case "trade": if (sel != null) sel.Trade = !sel.Trade; return;
                case "second": // none, heavy, move
                    if (sel == null) return;
                    sel.Extra = -1;
                    sel.Picking = rest != "none";
                    sel.Move = rest == "move";
                    return;
                case "swap":
                    char kind = rest == "" || rest[0] == swapIn ? CardKind.None : rest[0];
                    ClearChoice();
                    swapIn = kind;
                    return;
                case "searching":
                    ClearChoice();
                    searching = rest == "on";
                    return;
                case "search": Search(rest[0]); return;
                case "skip": Keep(); f.Search = CardSearchState.None; ClearChoice(); return;
                case "unsearch": if (slot > 0 && slot <= f.Plans.Count && f.Plans[slot - 1] != null) { Keep(); SetSearch(f, null); ClearChoice(); } return;
            }
        }

        /// <summary>The pointer is on something with this command, empty = no longer. true = the screen looks different now</summary>
        public bool Hover(string command)
        {
            if (sel == null && b.Retarget == null) command = "";
            if (command == hovered) return false;
            hovered = command;
            return true;
        }

        #endregion
    }
}
