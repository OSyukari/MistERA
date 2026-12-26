using System;
using System.Collections.Generic;

namespace CardCombat
{
    /// <summary>One step as it will go with what is planned so far</summary>
    public class CardStepPreview
    {
        public CardBattle Before, After;
        public List<CardLog> Log;
    }

    /// <summary>Attacker and target compared at the moment of the attack</summary>
    public class CardMatchup
    {
        public CardWhy Why;
        /// <summary>null if not possible</summary>
        public CardFighter Fighter, Target;
        public Card Card;
        /// <summary>What the attacker's action in this step came to, empty = falls before acting. Only if Why is None</summary>
        public List<CardLog> Rows = new List<CardLog>();
        public bool Hits;
        /// <summary>The planned target falls first, Target is somebody else</summary>
        public bool OtherTarget;
        public int Speed, Raw, Net, Posture, Hp, Track, Evasion, Dist, Reach;
        public bool Heavy, Misses, Guarded, Breaks, InGrapple, Pinned;
        public char EnemyGuard, NextCombo, ExpertGuard;
        /// <summary>The target attacks back in this step: card speeds of both, and if weapons clash</summary>
        public bool Exchange, Clash;
        public int OwnSpeed, FoeSpeed;
    }

    /// <summary>Looking ahead, and choosing for the party</summary>
    public class CardPlanner
    {
        readonly CardEngine E;
        CardRules R { get { return E.R; } }
        public CardPlanner(CardEngine engine) { E = engine; }

        /// <summary>The rest of the round as planned so far</summary>
        public List<CardStepPreview> Timeline(CardBattle b, out CardBattle end)
        {
            end = b.Preview();
            var l = new List<CardStepPreview>();
            for (int n = 0; n < 12 && end.Result == CardResult.Ongoing && !CardEngine.Done(end); n++)
            {
                var s = new CardStepPreview { Before = end.Clone() };
                end.Log = s.Log = new List<CardLog>();
                E.Resolve(end);
                s.After = end.Clone();
                l.Add(s);
            }
            return l;
        }

        /// <summary>The battle at the start of a later step, with only the earlier steps of this fighter planned</summary>
        public CardBattle StateAt(CardBattle b, int fighter, int step)
        {
            var c = b.Preview();
            var plans = c.Fighters[fighter].Plans;
            if (plans != null && plans.Count > step) plans.RemoveRange(step, plans.Count - step);
            for (int i = 0; i < step && c.Result == CardResult.Ongoing; i++) E.Resolve(c);
            return c;
        }

        CardBattle Try(CardBattle b)
        {
            var c = b.Preview();
            E.Resolve(c);
            return c;
        }

        /// <summary>b: the battle at the start of the step the plan is for. null if there is no such card or target</summary>
        public CardMatchup Matchup(CardBattle b, int fighter, CardPlan plan)
        {
            var c = b.Fighters[fighter].Find(plan.Card);
            if (c == null || plan.Target < 0 || plan.Target >= b.Fighters.Length) return null;
            var m = new CardMatchup { Why = E.Why(b, b.Fighters[fighter], plan), Card = c };
            int target = plan.Target;
            if (m.Why == CardWhy.None)
            { // play the step and look at both at the moment of the attack: faster characters may have changed everything by then
                var run = b.Preview();
                run.Watch = fighter;
                run.Seen = null;
                run.Fighters[fighter].Plan = plan;
                E.Resolve(run);
                foreach (var e in run.Log)
                {
                    if (e.Event != CardEvent.Action || e.Fighter != fighter) continue;
                    m.Rows.Add(e);
                    if (e.Result == CardOutcome.Hit) m.Hits = true;
                }
                if (run.Seen != null)
                {
                    m.OtherTarget = run.SeenTarget != target;
                    target = run.SeenTarget;
                    b = run.Seen;
                }
            }
            var f = m.Fighter = b.Fighters[fighter];
            var t = m.Target = b.Fighters[target];
            var d = E.Lib.Card(c.Kind);
            m.InGrapple = CardEngine.InGrapple(b, f);
            m.Heavy = plan.Extra >= 0 || d.Big;
            m.Speed = f.Speed + E.SpeedOf(b, f, CardUse.Attack, c.Kind);
            E.Numbers(f, t, CardEngine.Strikes(b, f, c.Kind) ? CardKind.Grapple : c.Kind, m.Heavy, m.InGrapple, out m.Raw, out m.Net, out m.Posture, out m.Hp);
            string act = CardEngine.Intent(t);
            m.EnemyGuard = t.Broken ? CardKind.None : t.Guard != CardKind.None ? t.Guard : act != null && act[0] == 'g' && act.Length > 1 ? act[1] : CardKind.None;
            m.Guarded = m.EnemyGuard != CardKind.None && m.EnemyGuard == d.Type;
            m.Track = d.Type == CardKind.None ? 1 : E.TrackOf(f, c.Kind, plan.Extra >= 0);
            m.Evasion = t.Moving ? R.MoveEvasion : 0;
            m.Misses = !t.Broken && m.Track < m.Evasion;
            m.Breaks = !t.Broken && !m.Misses && m.Posture >= t.Posture && m.Net > 0 && !m.Guarded;
            m.Dist = CardEngine.Dist(f, t);
            m.Reach = E.ReachOf(f, c.Kind);
            m.Pinned = CardEngine.Pinned(b, t);
            m.NextCombo = E.ComboNext(f, c);
            m.ExpertGuard = f.Skill >= 2 ? d.Guard : CardKind.None;
            E.LookAtExchange(b, f, c.Kind, plan.Trade, t, act, m);
            return m;
        }

        /// <summary>Everything a fighter could do in this step</summary>
        public List<CardPlan> Options(CardBattle b, CardFighter f)
        {
            var l = new List<CardPlan>();
            for (int i = 0; i < f.Hand.Count; i++)
            {
                var c = f.Hand[i];
                bool seen = false;
                for (int n = 0; n < i; n++) if (f.Hand[n].Kind == c.Kind && (f.Hand[n].From == CardFrom.Combo) == (c.From == CardFrom.Combo)) seen = true;
                if (seen) continue;
                Add(b, f, l, c, CardUse.Guard);
                Add(b, f, l, c, CardUse.Evade);
                if (f.Weapon.Mag > 0) Add(b, f, l, c, CardUse.Reload);
                if (f.Web > 0)
                {
                    Add(b, f, l, c, CardUse.AttackWeb);
                    foreach (var x in f.Hand) if (x != c) Add(b, f, l, c, CardUse.AttackWeb, extra: x.ID);
                }
                Add(b, f, l, c, CardUse.Move, dir: 1);
                Add(b, f, l, c, CardUse.Move, dir: -1);
                if (c.Kind != CardKind.Move)
                {
                    foreach (var x in f.Hand)
                    {
                        if (x.ID <= c.ID || x.Kind == CardKind.Move) continue;
                        Add(b, f, l, c, CardUse.Move, dir: 1, extra: x.ID);
                        Add(b, f, l, c, CardUse.Move, dir: -1, extra: x.ID);
                    }
                }
                foreach (var t in b.Fighters)
                {
                    if (t.Side == f.Side || !t.Up) continue;
                    Add(b, f, l, c, CardUse.Attack, target: t.Index);
                    foreach (var x in f.Hand) if (x != c) Add(b, f, l, c, CardUse.Attack, target: t.Index, extra: x.ID);
                }
            }
            return l;
        }

        void Add(CardBattle b, CardFighter f, List<CardPlan> l, Card c, CardUse use, int target = -1, int dir = 0, int extra = -1)
        {
            var p = new CardPlan { Use = use, Card = c.ID, Kind = c.Kind, Target = target, Dir = dir, Extra = extra };
            if (E.Why(b, f, p) == CardWhy.None) l.Add(p);
        }

        /// <summary>How good a battle looks for the party, with a look at where this fighter stands</summary>
        double Score(CardBattle b, int fighter)
        {
            double v = 0;
            foreach (var f in b.Fighters)
            {
                int s = f.Side == 0 ? -1 : 1;
                int n = f.Side == 0 ? f.Hand.Count + f.Gains.Count : f.Cards + f.Landed + (f.Set != null ? Math.Max(0, f.Set.Parts.Length - f.At) : 0);
                v += s * ((f.MaxHp - f.Hp) * 1.5 + (f.MaxPosture - f.Posture) * 0.5 + (f.Up ? 0 : 8) + (f.Broken && f.Up ? 3 : 0) + (CardEngine.Pinned(b, f) ? 3 : 0) - n * R.CardValue);
            }
            var me = b.Fighters[fighter];
            bool gun = me.Weapon.Gun;
            int near = -1;
            foreach (var x in b.Fighters) if (x.Side != me.Side && x.Up && (near < 0 || CardEngine.Dist(me, x) < near)) near = CardEngine.Dist(me, x);
            if (me.Up && near >= 0) v -= 1.5 * (gun ? near < 1 ? 1 : Math.Max(0, near - me.Weapon.Reach) : near);
            if (gun) v += 2.0 * me.Ammo / me.Weapon.Mag;
            if (me.Web > 0) v -= 1 + me.Web / 4.0;
            return v;
        }

        /// <summary>Plans the current step for the whole party: tries everything and compares, one step ahead. swaps: may also use the extra deck</summary>
        public void Auto(CardBattle b, bool swaps)
        {
            foreach (var f in b.Fighters)
            {
                if (f.Side != 0) continue;
                f.Plan = null;
                if (!f.Able) continue;
                var l = Options(b, f);
                if (l.Count == 0 && !(swaps && f.Hand.Count > 0)) continue;
                double best = Score(Try(b), f.Index) + 0.01;
                CardPlan pick = null;
                foreach (var p in l)
                {
                    f.Plan = p;
                    double v = Score(Try(b), f.Index);
                    if (v > best) { best = v; pick = p; }
                }
                f.Plan = pick;
                if (swaps) TrySwaps(b, f, best);
            }
        }

        void TrySwaps(CardBattle b, CardFighter f, double best)
        {
            char kind = CardKind.None;
            int discard = -1, target = -1;
            for (int i = 0; i < f.Extra.Count; i++)
            {
                char k = f.Extra[i];
                if (k == CardKind.Charge || f.Extra.IndexOf(k) != i) continue;
                foreach (var d in f.Hand)
                {
                    foreach (var t in b.Fighters)
                    {
                        if (t.Side == f.Side || !t.Up || t.Pos != f.Pos) continue;
                        var c = b.Clone();
                        var g = c.Fighters[f.Index];
                        g.Plan = null;
                        E.Swap(c, g, k, d.ID);
                        g.Plan = new CardPlan { Use = CardUse.Attack, Card = g.Hand[g.Hand.Count - 1].ID, Target = t.Index };
                        if (E.Why(c, g, g.Plan) != CardWhy.None) continue;
                        double v = Score(Try(c), f.Index) - 1.5; // it is gone afterwards
                        if (v > best) { best = v; kind = k; discard = d.ID; target = t.Index; }
                    }
                }
            }
            if (kind == CardKind.None) return;
            f.Plan = null;
            E.Swap(b, f, kind, discard);
            f.Plan = new CardPlan { Use = CardUse.Attack, Card = f.Hand[f.Hand.Count - 1].ID, Kind = kind, Target = target };
        }

        const string WantNear = "SVHT", WantFar = "STCV";

        /// <summary>Decides open searches for the party</summary>
        public void AutoSearch(CardBattle b)
        {
            foreach (var f in b.Fighters)
            {
                if (f.Side != 0 || f.Search == CardSearchState.None) continue;
                bool near = false;
                foreach (var t in b.Fighters) if (t.Side != f.Side && t.Up && t.Pos == f.Pos) near = true;
                char want = CardKind.None;
                foreach (char k in near ? WantNear : WantFar) if (want == CardKind.None && E.CanSearch(f, k)) want = k;
                if (want == CardKind.None) { f.Search = CardSearchState.None; continue; }
                if (f.Search == CardSearchState.Free) { E.Search(b, f, want, -1); continue; }
                bool has = false;
                Card spare = null;
                foreach (var c in f.Hand)
                {
                    if (E.Lib.Card(c.Kind).Type != CardKind.None) has = true;
                    if (spare == null && c.Kind == CardKind.Move) spare = c;
                }
                if (spare == null && !has && f.Hand.Count > 0) spare = f.Hand[0];
                if (!has && spare != null) E.Search(b, f, want, spare.ID);
                else f.Search = CardSearchState.None;
            }
        }
    }

    public partial class CardEngine
    {
        /// <summary>Does the target attack back in this step, and who is faster?</summary>
        internal void LookAtExchange(CardBattle b, CardFighter f, char kind, bool trade, CardFighter t, string act, CardMatchup m)
        {
            if (act == null || act[0] == 'g' || act == "M" || act == "B") return;
            char k = act[act.Length - 1];
            if (t.Target != f.Index && !TurnsTo(b, t, k, f, kind)) return;
            m.Exchange = true;
            m.OwnSpeed = SpeedOf(b, f, CardUse.Attack, kind);
            m.FoeSpeed = SpeedOf(t, k);
            m.Clash = !t.Broken && Clashes(f, kind, trade, t, k);
        }
    }
}
