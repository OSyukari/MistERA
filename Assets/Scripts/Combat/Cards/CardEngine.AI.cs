using System;
using System.Collections.Generic;

namespace CardCombat
{
    /// <summary>What enemies decide. They pick a whole set for the round, which is shown, and only one they can pay for</summary>
    public partial class CardEngine
    {
        static readonly CardSet Flees = new CardSet("flees", "B B"), RunsOff = new CardSet("runs_off", "B B"), CoversUp = new CardSet("covers_up", "g"),
            CoversUpBack = new CardSet("covers_up_back", "g B"), FallsBack = new CardSet("falls_back", "B"), StoneBack = new CardSet("stone_back", "R B");

        /// <summary>
        /// Whoever is alone first, then the nearest, then whoever fewer others go for.<br/>
        /// Cowards: with the numbers they close in and attack. Without them they guard while more are on the way, otherwise they throw something and
        /// fall back, or flee once cornered or outnumbered
        /// </summary>
        void Choose(CardBattle b, CardFighter f)
        {
            var foe = f.Foe;
            f.Set = null; f.At = 0;
            if (f.Fleeing) { f.Set = Flees; return; }
            bool grapple = InGrapple(b, f);
            var l = new List<CardFighter>();
            foreach (var x in b.Fighters) if (grapple ? Linked(f, x) : IsFoe(f, x)) l.Add(x);
            if (l.Count == 0) return;
            Shuffle(l, b);
            SortTargets(b, f, l);

            CardFighter free = null;
            if (grapple) free = f.Hold >= 0 && l.Contains(b.Fighters[f.Hold]) ? b.Fighters[f.Hold] : l[0];
            else foreach (var x in l) if (Busy(b, f, x) < R.PerTarget) { free = x; break; }
            var t = free ?? l[0];
            f.Target = t.Index;
            int dist = Dist(f, t), stoneReach = Lib.Card(CardKind.Stone).Reach;

            if (foe.Coward && !grapple)
            {
                if (free == null) { Stall(b, f, dist, stoneReach); return; } // enough of them at every target
                if (f.Cards < 1) { f.Set = CoversUp; return; } // out of cards: guards for free
                Odds(b, f, t, out bool outnumbered, out bool more, out bool coming);
                if (!more)
                {
                    if (coming) { Take(f, outnumbered && f.Cards > 1 ? CoversUpBack : CoversUp); return; }
                    if (dist > 0 && dist <= stoneReach && f.Cards >= 2 && f.Pos < R.Columns - 1) { Take(f, StoneBack); return; }
                    if (dist == 0 && f.Pos < R.Columns - 1 && !outnumbered) { Take(f, f.Cards >= 2 ? CoversUpBack : FallsBack); return; }
                    if (!Led(b, f)) { f.Fleeing = true; f.Set = Flees; return; }
                }
            }
            else if (free == null || dist > 1 && !IsBait(b, f, t) && !b.Rushing && !foe.Beast && foe.Stall.Count > 0) { Stall(b, f, dist, stoneReach); return; }

            if (foe.Hunter) { Hunt(b, f, t, grapple); return; }

            var can = new List<CardSet>();
            foreach (var s in foe.Sets) if (s.Price <= f.Cards && Fits(f, s, dist, grapple)) can.Add(s);
            if (can.Count > 0 && !grapple && WrestlesWithFriend(b, f, t))
            { // join in
                var join = new List<CardSet>();
                foreach (var s in can) if (s.Parts[0] == "G") join.Add(s);
                if (join.Count > 0) can = join;
            }
            if (can.Count == 0 && dist > 0 && f.Cards > 0)
                foreach (var s in foe.Close) if (s.Price <= f.Cards && Approaches(s, dist, stoneReach)) can.Add(s);
            if (can.Count > 0) Take(f, PickFresh(b, f, can));
        }

        static void Take(CardFighter f, CardSet s) { f.Set = s; f.Cards -= s.Price; }

        /// <summary>From a distance, while others are at the target</summary>
        static void Stall(CardBattle b, CardFighter f, int dist, int reach)
        {
            var can = new List<CardSet>();
            foreach (var s in f.Foe.Stall) if (s.Price <= f.Cards) can.Add(s);
            if (dist > 0 && dist <= reach && can.Count > 0) Take(f, Pick(can, b));
        }

        /// <summary>One that nobody else has picked this round, if there is any</summary>
        static CardSet PickFresh(CardBattle b, CardFighter f, List<CardSet> l)
        {
            var fresh = new List<CardSet>();
            foreach (var s in l)
            {
                bool taken = false;
                foreach (var x in b.Fighters) if (x.Side == 1 && x != f && x.Set != null && x.Set.ID == s.ID) { taken = true; break; }
                if (!taken) fresh.Add(s);
            }
            return Pick(fresh.Count > 0 ? fresh : l, b);
        }

        /// <summary>Every attack of the set is in reach when its step comes, and no step is wasted</summary>
        bool Fits(CardFighter f, CardSet s, int d, bool grapple)
        {
            foreach (string x in s.Parts)
            {
                if (x == "M") { if (d == 0) return false; d--; }
                else if (x == "B") { if (grapple || f.Pos >= R.Columns - 1) return false; d++; }
                else if (x != "g")
                {
                    char k = x[x.Length - 1];
                    var c = Lib.Card(k);
                    if (d > c.Reach || d < c.Near) return false;
                    if (k == CardKind.Charge || k == CardKind.Pounce) { if (grapple) return false; d = 0; }
                }
            }
            return true;
        }

        static bool Approaches(CardSet s, int d, int stoneReach)
        {
            foreach (string x in s.Parts)
            {
                if (x == "M") { if (d == 0) return false; d--; }
                else if (x == "R" && (d == 0 || d > stoneReach)) return false;
            }
            return true;
        }

        static bool WrestlesWithFriend(CardBattle b, CardFighter f, CardFighter t)
        {
            foreach (var x in b.Fighters) if (x.Side == f.Side && Linked(t, x)) return true;
            return false;
        }

        /// <summary>How many others go for this one</summary>
        static int Busy(CardBattle b, CardFighter f, CardFighter t)
        {
            int n = 0;
            foreach (var x in b.Fighters) if (x.Side == 1 && x != f && x.Set != null && x.Target == t.Index) n++;
            return n;
        }

        /// <summary>On its own and close enough. A party of one counts once the fight is under way</summary>
        static bool IsBait(CardBattle b, CardFighter f, CardFighter t) { return b.Round > 1 && Dist(f, t) <= 2 && Apart(b, t); }

        static void SortTargets(CardBattle b, CardFighter f, List<CardFighter> l)
        {
            for (int i = 1; i < l.Count; i++)
            {
                var x = l[i];
                int n = i;
                while (n > 0 && Before(b, f, x, l[n - 1])) { l[n] = l[n - 1]; n--; }
                l[n] = x;
            }
        }

        static bool Before(CardBattle b, CardFighter f, CardFighter x, CardFighter y)
        {
            int dx = Dist(f, x), dy = Dist(f, y);
            if (dx > 0 != dy > 0) return dx == 0;
            bool bx = IsBait(b, f, x), by = IsBait(b, f, y);
            if (bx != by) return bx;
            if (dx != dy) return dx < dy;
            return Busy(b, f, x) < Busy(b, f, y);
        }

        /// <summary>While a leader is still in the fight, nobody of its side flees</summary>
        static bool Led(CardBattle b, CardFighter f)
        {
            foreach (var x in b.Fighters) if (x.Side == f.Side && x.Up && x.Foe != null && x.Foe.Leader) return true;
            return false;
        }

        /// <summary>Who can fight around this target: enemies as near to it as f, and the target's friends next to it. coming: more are on the way</summary>
        static void Odds(CardBattle b, CardFighter f, CardFighter t, out bool outnumbered, out bool more, out bool coming)
        {
            int own = 0, other = 0, total = 0, dist = Dist(f, t);
            bool behind = false;
            foreach (var x in b.Fighters)
            {
                if (!x.Able) continue;
                int d = Dist(x, t);
                if (x.Side == t.Side) { if (d <= 1) other++; continue; }
                if (d <= dist) own++;
                if (x.Fleeing) continue;
                total++;
                if (x != f && d > dist) behind = true;
            }
            outnumbered = own < other;
            more = own > other;
            coming = total > other && behind;
        }

        /// <summary>An ambusher: web, pounce, bite. Goes on with whoever is caught, otherwise it runs off. The same situation always gives the same answer</summary>
        void Hunt(CardBattle b, CardFighter f, CardFighter t, bool grapple)
        {
            if (!grapple)
            { // whoever hangs in a web comes first
                CardFighter stuck = null;
                foreach (var x in b.Fighters) if (IsFoe(f, x) && x.Web > 0 && (stuck == null || Dist(f, x) < Dist(f, stuck))) stuck = x;
                if (stuck != null) { t = stuck; f.Target = t.Index; }
            }
            bool grabbed = false;
            foreach (var x in b.Fighters) if (Linked(f, x) && x.Hold == f.Index) grabbed = true;
            int d = Dist(f, t);
            bool holds = f.Hold == t.Index;
            string s;
            if (grabbed) s = "G G"; // cannot get away
            else if (f.Hp * 2 <= f.MaxHp || !(holds || t.Web > 0 || b.Round == 1)) { f.Hold = -1; f.Fleeing = true; f.Set = RunsOff; return; }
            else if (holds || d == 0) s = "G G";
            else if (t.Web > 0) s = d == 1 ? "P G" : d == 2 ? "M P" : "M";
            else s = d <= 2 ? "W P" : "M";
            if (f.Cards < 1) return;
            if (s.Length > 1 && f.Cards < 2) s = s.Substring(0, 1);
            CardSet set = null;
            foreach (var x in f.Foe.Sets) if (set == null && x.Steps == s) set = x;
            foreach (var x in f.Foe.Close) if (set == null && x.Steps == s) set = x;
            Take(f, set ?? new CardSet("hunts", s));
        }
    }
}
