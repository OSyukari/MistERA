using System;
using System.Collections.Generic;

namespace CardCombat
{
    /// <summary>
    /// The rules. A round is a row of steps: in each step everybody plays at most one card, then all of them resolve by speed. No limit on steps.<br/>
    /// CardEngine.cs: setup, rounds, who can do what. CardEngine.Resolve.cs: one step. CardEngine.AI.cs: what enemies decide. CardPlanner.cs: looking ahead, Auto
    /// </summary>
    public partial class CardEngine
    {
        public readonly CardLibrary Lib;
        public readonly CardRules R;

        public CardEngine(CardLibrary lib) { Lib = lib; R = lib.Rules; }

        #region setup

        public CardBattle Create(List<CardPerson> party, List<CardFoe> foes, Func<double> rand)
        {
            var b = new CardBattle { Rand = rand, Fighters = new CardFighter[party.Count + foes.Count] };
            for (int i = 0; i < party.Count; i++)
            {
                var d = party[i];
                var f = Fighter(b, i, d, 0, R.StartA);
                var w = f.Weapon = Lib.Weapon(d.Weapon);
                f.Damage = w.Damage;
                f.Skill = d.Skill;
                f.Ammo = w.Mag;
                f.Hand = new List<Card>(); f.Pile = new List<Card>(); f.Used = new List<Card>();
                f.Gains = new List<char>(); f.Extra = new List<char>(); f.Plans = new List<CardPlan>();
                f.Hits = new List<CardHit> { new CardHit { ID = w.Gun ? CardLibrary.Fists : w.ID, Damage = w.Gun ? R.Fists : w.Damage } };
                int close = R.CloseCombat[Math.Min(f.Skill, R.CloseCombat.Length - 1)];
                if (close > 0) f.Hits.Add(new CardHit { ID = CardLibrary.CloseCombat, Damage = close });
                foreach (var c in d.Extra ?? w.Extra) for (int n = 0; n < c.Count; n++) f.Extra.Add(c.Kind);
                foreach (var c in d.Pool ?? w.Pool) for (int n = 0; n < c.Count; n++) f.Pile.Add(new Card(b.NextID++, c.Kind));
                Shuffle(f.Pile, b);
                Draw(b, f, R.Start);
            }
            for (int i = 0; i < foes.Count; i++)
            {
                var d = foes[i];
                var f = Fighter(b, party.Count + i, d, 1, d.Col >= 0 ? d.Col : R.StartB);
                f.Foe = d;
                f.Damage = d.Damage;
                f.Skill = d.Skill;
                f.Hits = d.Hits;
                f.Cards = d.Start;
            }
            StartRound(b);
            return b;
        }

        CardFighter Fighter(CardBattle b, int index, CardBody d, int side, int pos)
        {
            return b.Fighters[index] = new CardFighter
            {
                Index = index, Side = side, Hp = d.Hp, MaxHp = d.Hp, Posture = d.Posture, MaxPosture = d.Posture, Weight = d.Weight, Armor = d.Armor, BaseSpeed = d.Speed, Pos = pos
            };
        }

        #endregion
        #region small things

        static void Shuffle<T>(List<T> l, CardBattle b)
        {
            for (int i = l.Count - 1; i > 0; i--)
            {
                int j = (int)Math.Floor(b.Rand() * (i + 1));
                var x = l[i]; l[i] = l[j]; l[j] = x;
            }
        }

        static T Pick<T>(List<T> l, CardBattle b) { return l[(int)Math.Floor(b.Rand() * l.Count)]; }

        static CardLog Say(CardBattle b, CardEvent ev, CardFighter f, int target = -1)
        {
            var e = new CardLog { Event = ev, Round = b.Round, Step = b.Step + 1, Fighter = f == null ? -1 : f.Index, Target = target };
            b.Log.Add(e);
            return e;
        }

        public static int Dist(CardFighter a, CardFighter t) { return Math.Abs(a.Pos - t.Pos); }
        static bool IsFoe(CardFighter f, CardFighter x) { return x.Side != f.Side && x.Up; }

        public static List<CardFighter> Foes(CardBattle b, CardFighter f)
        {
            var l = new List<CardFighter>();
            foreach (var x in b.Fighters) if (IsFoe(f, x)) l.Add(x);
            return l;
        }

        /// <summary>
        /// In the same grapple. Everyone in a grapple can only attack each other, and can neither move nor evade.<br/>
        /// Held with a broken posture = pinned: does not recover until the holder lets go, which happens when it breaks or falls
        /// </summary>
        public static bool Linked(CardFighter f, CardFighter x) { return x != f && x.Up && (x.Hold == f.Index || f.Hold == x.Index); }

        public static bool InGrapple(CardBattle b, CardFighter f)
        {
            foreach (var x in b.Fighters) if (Linked(f, x)) return true;
            return false;
        }

        public static bool Pinned(CardBattle b, CardFighter f)
        {
            if (!f.Broken) return false;
            foreach (var x in b.Fighters) if (x.Up && x.Hold == f.Index) return true;
            return false;
        }

        /// <summary>The party faces right, enemies left</summary>
        static int Ahead(CardFighter f) { return f.Side == 0 ? 1 : -1; }

        /// <summary>Nobody gets past an opponent in the same column, only back</summary>
        public static bool Wall(CardBattle b, CardFighter f, int dir)
        {
            if (dir != Ahead(f)) return false;
            foreach (var x in b.Fighters) if (IsFoe(f, x) && x.Pos == f.Pos && !x.Broken) return true;
            return false;
        }

        /// <summary>A charge breaks through if the charger is heavier than everyone in the way together</summary>
        static bool Barred(CardBattle b, CardFighter f, int dir)
        {
            if (!Wall(b, f, dir)) return false;
            int weight = 0;
            foreach (var x in b.Fighters) if (IsFoe(f, x) && x.Pos == f.Pos && !x.Broken) weight += x.Weight;
            return weight >= f.Weight;
        }

        /// <summary>Nobody of the own side in the same or a neighbouring column</summary>
        public static bool Apart(CardBattle b, CardFighter t)
        {
            foreach (var x in b.Fighters) if (x != t && x.Side == t.Side && x.Up && Dist(x, t) <= 1) return false;
            return true;
        }

        public int ReachOf(CardFighter f, char kind) { return kind == CardKind.Shoot ? f.Weapon.Reach : Lib.Card(kind).Reach; }
        public int NearOf(CardFighter f, char kind) { return kind == CardKind.Shoot ? f.Weapon.Near : Lib.Card(kind).Near; }
        public int TrackOf(CardFighter f, char kind, bool heavy)
        {
            if (kind == CardKind.Shoot) return f.Weapon.Track + f.Skill + (heavy ? 1 : 0);
            return Lib.Card(kind).Track - (f.Foe != null && f.Foe.Clumsy ? 1 : 0);
        }
        int SpeedOf(CardFighter f, char kind)
        {
            if (kind == CardKind.Shoot) return f.Weapon.Speed;
            var d = kind == CardKind.None ? null : Lib.Card(kind);
            return d == null ? 0 : d.Speed;
        }
        /// <summary>Speed the card adds. A Shoot card used for the fists has no bullet that flies ahead, and a card only used up for a move or a reload adds nothing</summary>
        public int SpeedOf(CardBattle b, CardFighter f, CardUse use, char kind)
        {
            if (use != CardUse.Attack && use != CardUse.AttackWeb) return 0;
            if (kind == CardKind.Shoot && (use == CardUse.AttackWeb || Strikes(b, f, kind))) return 0;
            return SpeedOf(f, kind);
        }

        /// <summary>In a grapple a Shoot card that cannot fire (empty, or a rifle) is a strike with the fists instead, so nobody is stuck in it</summary>
        public static bool Strikes(CardBattle b, CardFighter f, char kind) { return kind == CardKind.Shoot && (f.Ammo < 1 || f.Weapon.Near > 0) && InGrapple(b, f); }

        /// <summary>The weapon's next move after an attack or a guard with this card, whether it worked or not. One combo per round, only for somebody trained</summary>
        public char ComboNext(CardFighter f, Card c)
        {
            if (f.Skill < 1 || c == null || f.Weapon == null || (c.From != CardFrom.Combo && f.Chained) || f.Hand.Count >= R.Hand) return CardKind.None;
            return f.Weapon.After(c.Kind);
        }

        #endregion
        #region damage

        /// <summary>Damage after armor, split into posture and HP. A grab is posture only</summary>
        void Split(CardFighter t, int dmg, bool grab, out int po, out int hp)
        {
            if (grab) { po = t.Broken ? 0 : Math.Min(t.Posture, dmg); hp = 0; return; }
            if (t.Broken) { po = 0; hp = dmg; return; }
            int share = (int)Math.Ceiling(dmg * R.PostureShare), full = Math.Max(1, Round(share * Math.Min(1, Math.Sqrt(R.HeavyFrom / t.Weight))));
            po = Math.Min(t.Posture, full);
            hp = dmg - share + full - po;
        }

        static int Round(double x) { return (int)Math.Floor(x + 0.5); }

        /// <summary>What an attack would do to a target that does not stop it. inGrapple: a grapple card hits with everything instead of grabbing</summary>
        public void Numbers(CardFighter f, CardFighter t, char kind, bool heavy, bool inGrapple, out int raw, out int net, out int po, out int hp)
        {
            bool grapple = kind == CardKind.Grapple, all = grapple && inGrapple;
            if (all)
            {
                raw = 0;
                foreach (var h in f.Hits) raw += Math.Max(0, h.Damage - t.Armor);
            }
            else if (grapple) raw = Math.Max(1, Round((double)(R.Grab * f.Weight) / t.Weight));
            else
            {
                bool pierces = (kind == CardKind.Thrust || kind == CardKind.Shoot && !f.Weapon.Blunt) && t.Foe != null && t.Foe.Bones;
                raw = (int)Math.Floor(f.Damage * (heavy || Lib.Card(kind).Big ? R.Heavy : 1) * (pierces ? R.BonesPierce : 1));
            }
            net = grapple ? raw : Math.Max(0, raw - t.Armor);
            Split(t, net, grapple && !all, out po, out hp);
        }

        #endregion
        #region rounds

        void Draw(CardBattle b, CardFighter f, int n)
        {
            for (; n > 0 && f.Hand.Count < R.Hand; n--)
            {
                if (f.Pile.Count == 0)
                {
                    f.Pile.AddRange(f.Used);
                    f.Used.Clear();
                    Shuffle(f.Pile, b);
                }
                if (f.Pile.Count == 0) return;
                f.Hand.Add(f.Pile[f.Pile.Count - 1]);
                f.Pile.RemoveAt(f.Pile.Count - 1);
            }
        }

        void StartRound(CardBattle b)
        {
            b.Round++; b.Step = 0; b.Pending = null; b.Retarget = null;
            foreach (var f in b.Fighters)
            {
                if (!f.Up) continue;
                f.Speed = f.BaseSpeed + 1 + (int)Math.Floor(b.Rand() * R.Die) + (b.Round == 1 && f.Foe != null && f.Foe.Ambush ? R.Ambush : 0);
                f.Moved = f.Chained = false;
                if (f.Side == 0) f.Plans.Clear();
            }
            bool near = false;
            foreach (var f in b.Fighters)
            {
                if (f.Side == 1) f.Set = null;
                if (f.Side != 1 || !f.Able) continue;
                foreach (var t in b.Fighters) if (IsFoe(f, t) && Dist(f, t) <= 1) near = true;
            }
            b.Waited = near ? 0 : b.Waited + 1;
            b.Rushing = b.Waited > R.Patience;
            foreach (var f in b.Fighters)
            {
                if (f.Side != 1 || !f.Able) continue;
                Choose(b, f);
                if (f.Set != null) f.Set = RollGuards(b, f.Set);
            }
        }

        /// <summary>g in a set = a guard, against horizontal or vertical: rolled each time, and shown</summary>
        static CardSet RollGuards(CardBattle b, CardSet s)
        {
            string[] rolled = null;
            for (int i = 0; i < s.Parts.Length; i++)
            {
                if (s.Parts[i] != "g") continue;
                if (rolled == null) rolled = (string[])s.Parts.Clone();
                rolled[i] = b.Rand() < 0.5 ? "gH" : "gV";
            }
            return rolled == null ? s : new CardSet(s.ID, string.Join(" ", rolled), s.Cost);
        }

        public void EndRound(CardBattle b)
        {
            foreach (var f in b.Fighters)
            {
                if (!f.Up) continue;
                if (f.Broken && (--f.BrokenFor > 0 || Pinned(b, f))) { f.Search = CardSearchState.None; continue; } // still open next round, and draws nothing
                if (f.Side == 0)
                {
                    for (int i = f.Hand.Count - 1; i >= 0; i--) if (f.Hand[i].From == CardFrom.Combo) f.Hand.RemoveAt(i); // a follow-up not used in time is gone
                    Draw(b, f, Drawn(f.Hand.Count));
                    foreach (char k in f.Gains) if (f.Hand.Count < R.Hand) f.Hand.Add(new Card(b.NextID++, k, CardFrom.Copy));
                    f.Gains.Clear();
                    f.Search = CardSearchState.None;
                }
                else
                {
                    f.Cards = Math.Min(f.Foe.Max, f.Cards + Drawn(f.Cards) + f.Landed);
                    f.Landed = 0;
                    f.Set = null;
                }
                f.Posture = f.Broken ? f.MaxPosture : Math.Min(f.MaxPosture, f.Posture + R.PostureBack);
                f.Broken = false;
            }
            StartRound(b);
        }

        int Drawn(int has) { return Math.Min(R.Draw, Math.Max(0, R.DrawTo - has)); }

        /// <summary>What an enemy does in this step, null = nothing</summary>
        public static string Intent(CardFighter f)
        {
            return f.Side == 1 && f.Able && f.Set != null && f.At < f.Set.Parts.Length ? f.Set.Parts[f.At] : null;
        }

        /// <summary>Nobody has anything left to do in this round. The party may still plan more</summary>
        public static bool Done(CardBattle b)
        {
            if (b.Pending != null || b.Retarget != null) return false;
            foreach (var f in b.Fighters)
            {
                if (Intent(f) != null || f.Plan != null) return false;
                if (f.Side == 0) foreach (var p in f.Plans) if (p != null && p.Use != CardUse.Pass) return false;
            }
            return true;
        }

        /// <summary>Resolve Combat: possible once every enemy still standing is fleeing</summary>
        public static bool CanResolve(CardBattle b)
        {
            if (b.Result != CardResult.Ongoing || b.Pending != null || b.Retarget != null) return false;
            bool any = false;
            foreach (var f in b.Fighters)
            {
                if (f.Side != 1 || !f.Up) continue;
                if (!f.Fleeing) return false;
                any = true;
            }
            return any;
        }

        /// <summary>Let them go. A victory, whoever is pinned stays behind</summary>
        public bool ResolveCombat(CardBattle b)
        {
            if (!CanResolve(b)) return false;
            foreach (var f in b.Fighters)
            {
                if (f.Side != 1 || !f.Up || Pinned(b, f)) continue;
                f.Fled = true;
                Say(b, CardEvent.GetsAway, f);
            }
            b.Result = CardResult.Victory;
            return true;
        }

        #endregion
        #region playing cards

        /// <summary>Can the party's fighter do this now?</summary>
        public CardWhy Why(CardBattle b, CardFighter f, CardPlan p)
        {
            if (p == null) return CardWhy.NoPlan;
            if (p.Use == CardUse.Pass) return f.Able ? CardWhy.None : CardWhy.CannotAct;
            var c = f.Find(p.Card);
            if (c == null || p.Kind != CardKind.None && c.Kind != p.Kind) return CardWhy.NotInHand;
            if (!f.Able) return CardWhy.CannotAct;
            var d = Lib.Card(c.Kind);
            if (p.Use == CardUse.Guard) return d.Guard != CardKind.None ? CardWhy.None : CardWhy.CannotGuard;
            bool grapple = InGrapple(b, f), leaves = p.Use == CardUse.Move || p.Use == CardUse.Evade;
            bool second = p.Extra >= 0 && p.Extra != p.Card && f.Find(p.Extra) != null;
            if (grapple && leaves) return CardWhy.InGrapple;
            if (f.Web > 0 && leaves) return CardWhy.StuckInWeb;
            if (p.Use == CardUse.AttackWeb)
            {
                if (f.Web <= 0) return CardWhy.NotInWeb;
                if (d.Type == CardKind.None || c.Kind == CardKind.Charge || c.Kind == CardKind.Grapple) return CardWhy.NeedsAttack;
                return p.Extra >= 0 && !second ? CardWhy.CannotBeHeavy : CardWhy.None;
            }
            if (p.Use == CardUse.Reload) return f.Weapon.Mag <= 0 ? CardWhy.NothingToReload : grapple ? CardWhy.InGrapple : f.Ammo >= f.Weapon.Mag ? CardWhy.MagazineFull : CardWhy.None;
            if (p.Use == CardUse.Evade) return c.Kind == CardKind.Move ? CardWhy.None : CardWhy.CannotEvade;
            if (p.Use == CardUse.Move)
            {
                if (c.Kind != CardKind.Move && !second) return CardWhy.NeedsSecondCard;
                if (f.Pos + p.Dir < 0 || f.Pos + p.Dir >= R.Columns) return CardWhy.NoRoom;
                return Wall(b, f, p.Dir) ? CardWhy.EnemyInTheWay : CardWhy.None;
            }
            var t = p.Target >= 0 && p.Target < b.Fighters.Length ? b.Fighters[p.Target] : null;
            if (d.Type == CardKind.None) return CardWhy.NotAnAttack;
            if (t == null || !IsFoe(f, t)) return CardWhy.NoTarget;
            if (grapple && !Linked(f, t)) return CardWhy.OnlyInGrapple;
            if (c.Kind == CardKind.Charge && f.Web > 0) return CardWhy.StuckInWeb;
            if (c.Kind == CardKind.Charge && !f.Moved) return CardWhy.NeedsMove;
            if (Strikes(b, f, c.Kind)) return p.Extra >= 0 ? CardWhy.CannotAimFists : CardWhy.None;
            if (c.Kind == CardKind.Shoot && f.Ammo < 1) return CardWhy.NoBullets;
            if (Dist(f, t) > ReachOf(f, c.Kind)) return CardWhy.OutOfReach;
            if (Dist(f, t) < NearOf(f, c.Kind)) return CardWhy.TooClose;
            if (c.Kind == CardKind.Charge && Dist(f, t) > 0 && Barred(b, f, Math.Sign(t.Pos - f.Pos))) return CardWhy.EnemyInTheWay;
            if (p.Extra >= 0 && (!second || c.Kind == CardKind.Charge || c.Kind == CardKind.Grapple)) return CardWhy.CannotBeHeavy;
            return CardWhy.None;
        }

        static Card Spend(CardFighter f, int id)
        {
            for (int i = 0; i < f.Hand.Count; i++)
            {
                if (f.Hand[i].ID != id) continue;
                var c = f.Hand[i];
                f.Hand.RemoveAt(i);
                Put(f, c);
                return c;
            }
            return null;
        }

        /// <summary>Where a card goes after use. Copies, follow-ups and swapped in cards are gone</summary>
        static void Put(CardFighter f, Card c)
        {
            if (c.From == CardFrom.Search) f.Extra.Add(c.Kind);
            else if (c.From == CardFrom.Pile) f.Used.Add(c);
        }

        /// <summary>ID of a card gained in the middle of a round. Depends only on who gets it and when, so a card planned in the preview is the same one
        /// in the real step, whatever the others do. what: 1 follow-up, 2 planned search, 3 search by hand</summary>
        static int LaterID(CardBattle b, CardFighter f, int what) { return (f.Index + 1) * 1000000 + b.Round * 10000 + b.Step * 10 + what; }

        /// <summary>Discard one card for one of the extra deck, at any time. Gone for the fight once used</summary>
        public bool Swap(CardBattle b, CardFighter f, char kind, int discard)
        {
            int i = f.Extra.IndexOf(kind);
            if (i < 0 || !f.Able || f.Find(discard) == null) return false;
            f.Extra.RemoveAt(i);
            Spend(f, discard);
            if (f.Plan != null && (f.Plan.Card == discard || f.Plan.Extra == discard)) f.Plan = null;
            for (int n = 0; n < f.Plans.Count; n++) if (f.Plans[n] != null && (f.Plans[n].Card == discard || f.Plans[n].Extra == discard)) f.Plans[n] = null;
            f.Hand.Add(new Card(b.NextID++, kind, CardFrom.Swap));
            Say(b, CardEvent.SwapsIn, f).Kind = kind;
            return true;
        }

        static bool Has(List<Card> l, char kind)
        {
            for (int i = 0; i < l.Count; i++) if (l[i].Kind == kind) return true;
            return false;
        }

        public bool CanSearch(CardFighter f, char kind)
        {
            return f.Side == 0 && f.Search != CardSearchState.None && R.Search.IndexOf(kind) >= 0 && (f.Extra.Contains(kind) || Has(f.Pile, kind) || Has(f.Used, kind));
        }

        /// <summary>Discard one card for one attack card, or for free after a grab. planned: part of a planned step, see CardPlan.Search</summary>
        public bool Search(CardBattle b, CardFighter f, char kind, int discard, bool planned = false)
        {
            if (!CanSearch(f, kind)) return false; // a grab may find the next Grapple. That one earns nothing, so it does not go on forever
            bool pay = f.Search == CardSearchState.Pay;
            if (pay && f.Find(discard) == null) return false;
            Card got;
            int i = f.Extra.IndexOf(kind);
            if (i >= 0)
            {
                f.Extra.RemoveAt(i);
                got = new Card(LaterID(b, f, planned ? 2 : 3), kind, CardFrom.Search);
            }
            else
            { // the lowest ID, so that the preview and the real step find the same card
                var from = Has(f.Pile, kind) ? f.Pile : f.Used;
                int at = -1;
                for (int n = 0; n < from.Count; n++) if (from[n].Kind == kind && (at < 0 || from[n].ID < from[at].ID)) at = n;
                got = from[at];
                from.RemoveAt(at);
            }
            if (pay) Spend(f, discard);
            f.Hand.Add(got);
            f.Search = CardSearchState.None;
            if (!b.IsPreview) Shuffle(f.Pile, b);
            Say(b, CardEvent.Finds, f).Kind = kind;
            return true;
        }

        #endregion
    }
}
