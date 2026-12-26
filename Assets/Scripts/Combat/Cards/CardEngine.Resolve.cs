using System;
using System.Collections.Generic;

namespace CardCombat
{
    public partial class CardEngine
    {
        /// <summary>Plays one step. If it stops because a target is already down, b.Retarget is set: call Retarget</summary>
        public void Resolve(CardBattle b)
        {
            if (b.Pending != null) { Continue(b); return; }
            var step = new CardStep();
            var acts = step.Acts;
            foreach (var f in b.Fighters)
            {
                f.Guard = CardKind.None; f.GuardCard = null; f.Tried = -1; f.Search = CardSearchState.None;
                f.Evading = f.Moving = f.Dodged = f.WasHit = f.GuardPaid = false;
                var a = f.Side == 0 ? PartyAct(b, f) : FoeAct(b, f);
                if (a != null) acts.Add(a);
            }
            foreach (var a in acts)
            {
                a.CardSpeed = SpeedOf(b, a.Fighter, a.Use, a.Kind);
                a.Speed = a.Fighter.Speed + a.CardSpeed;
            }
            SortBySpeed(acts);
            MeetAttackers(b, acts);
            Exchanges(acts);
            b.Pending = step;
            Continue(b);
        }

        CardAct PartyAct(CardBattle b, CardFighter f)
        {
            var p = f.Plan;
            if (p == null && f.Plans.Count > 0) { p = f.Plans[0]; f.Plans.RemoveAt(0); }
            var no = p != null && p.Use != CardUse.Pass ? Why(b, f, p) : CardWhy.None;
            if (no != CardWhy.None && f.Up)
            {
                var e = Say(b, CardEvent.Action, f, p.Target);
                e.Speed = f.Speed; e.Use = p.Use; e.Kind = p.Kind; e.Result = CardOutcome.Failure; e.Detail = CardDetail.ActionLost; e.Why = no;
            }
            if (p == null || p.Use == CardUse.Pass || no != CardWhy.None) { f.Plan = null; return null; }
            var c = Spend(f, p.Card);
            var a = new CardAct { Fighter = f, Use = p.Use, Kind = c.Kind, Target = p.Target, Dir = p.Dir, Card = c, Search = p.Search };
            f.Trade = p.Trade;
            if ((p.Use == CardUse.Attack || p.Use == CardUse.AttackWeb) && p.Extra >= 0) { Spend(f, p.Extra); a.Heavy = true; }
            if (p.Use == CardUse.Move && c.Kind != CardKind.Move) Spend(f, p.Extra);
            if (p.Use == CardUse.Guard) { f.Guard = Lib.Card(c.Kind).Guard; f.GuardCard = c; }
            if (p.Use == CardUse.Attack && f.Skill >= 2) f.Guard = Lib.Card(c.Kind).Guard; // expert: attack and guard in one
            return a;
        }

        CardAct FoeAct(CardBattle b, CardFighter f)
        {
            string x = Intent(f);
            if (x == null) return null;
            if (x[0] == 'g')
            {
                f.Guard = x.Length > 1 ? x[1] : CardKind.None;
                f.Posture = Math.Min(f.MaxPosture, f.Posture + R.GuardPosture);
                return new CardAct { Fighter = f, Use = CardUse.Guard };
            }
            if (x == "B") { f.Hold = -1; return new CardAct { Fighter = f, Use = CardUse.Move, Dir = -Ahead(f) }; }
            if (x == "M") return new CardAct { Fighter = f, Use = CardUse.Move, Dir = Math.Sign(b.Fighters[f.Target].Pos - f.Pos) };
            return new CardAct { Fighter = f, Use = CardUse.Attack, Kind = x[x.Length - 1], Target = f.Target, Heavy = x[0] == 'h' };
        }

        /// <summary>Fastest first, the party before enemies. Keeps the order of equals</summary>
        static void SortBySpeed(List<CardAct> acts)
        {
            for (int i = 1; i < acts.Count; i++)
            {
                var a = acts[i];
                int n = i;
                while (n > 0 && (acts[n - 1].Speed < a.Speed || acts[n - 1].Speed == a.Speed && acts[n - 1].Fighter.Side > a.Fighter.Side)) { acts[n] = acts[n - 1]; n--; }
                acts[n] = a;
            }
        }

        /// <summary>Attacked while attacking: some enemies break off and meet the attacker, the fastest one if there are several</summary>
        void MeetAttackers(CardBattle b, List<CardAct> acts)
        {
            foreach (var e in acts)
            {
                if (e.Use != CardUse.Attack || e.Fighter.Side != 1) continue;
                CardAct first = null;
                bool already = false;
                foreach (var a in acts)
                {
                    if (a.Use != CardUse.Attack || a.Fighter.Side != 0 || a.Target != e.Fighter.Index || !TurnsTo(b, e.Fighter, e.Kind, a.Fighter, a.Kind)) continue;
                    if (first == null) first = a;
                    if (a.Fighter.Index == e.Target) already = true;
                }
                if (first == null || already) continue;
                e.Note = CardNote.BreaksOff; e.NoteA = e.Target;
                e.Target = first.Fighter.Index;
            }
        }

        /// <summary>Two attack each other. The faster card goes first whatever the dice say, at the moment the other one would have acted</summary>
        void Exchanges(List<CardAct> acts)
        {
            var all = acts.ToArray();
            foreach (var a in all)
            {
                if (a.Use != CardUse.Attack) continue;
                CardAct o = null;
                foreach (var x in acts) if (x.Use == CardUse.Attack && x.Fighter.Index == a.Target && x.Target == a.Fighter.Index) { o = x; break; }
                if (o == null || a.CardSpeed <= o.CardSpeed || acts.IndexOf(a) < acts.IndexOf(o)) continue;
                acts.Remove(a);
                acts.Insert(acts.IndexOf(o), a);
                a.Note = CardNote.Exchange; a.NoteA = a.CardSpeed; a.NoteB = o.CardSpeed;
            }
        }

        // Clash: two attack each other with weapons, equally fast. If one of them backs off to protect themselves, the weapons clash. If neither does,
        // both hits land. The player chooses for each attack, once trained. Enemies always do the same, see CardFoe.Clash.
        // A guard that already stops one of the two goes first
        static bool Armed(CardFighter f) { return f.Foe == null || !f.Foe.Beast && !f.Foe.Unarmed; }
        bool Meets(CardFighter f, char kind, CardFighter t, char tKind) { return CardKind.IsBlade(kind) && CardKind.IsBlade(tKind) && SpeedOf(f, kind) == SpeedOf(t, tKind) && Armed(f) && Armed(t); }
        static bool BacksOff(CardFighter f, bool trade) { return f.Side == 1 ? f.Foe.Clash : f.Skill >= 1 && !trade; }
        bool Clashes(CardFighter f, char kind, bool trade, CardFighter t, char tKind)
        {
            return Meets(f, kind, t, tKind) && (BacksOff(f, trade) || BacksOff(t, t.Trade)) && t.Guard != kind && f.Guard != tKind;
        }
        /// <summary>Does enemy e break off its attack to meet this attack by f? Not out of a grapple with somebody else</summary>
        bool TurnsTo(CardBattle b, CardFighter e, char eKind, CardFighter f, char kind)
        {
            return e.Foe.Clash && Meets(e, eKind, f, kind) && (!InGrapple(b, e) || Linked(e, f));
        }

        static CardLog Row(CardBattle b, CardAct a, CardOutcome result, CardDetail detail = CardDetail.None)
        {
            var e = Say(b, CardEvent.Action, a.Fighter, a.Target);
            e.Speed = a.Speed; e.Use = a.Use; e.Kind = a.Kind; e.Heavy = a.Heavy; e.Result = result; e.Detail = detail;
            if (detail != CardDetail.Interrupted) { e.Note = a.Note; e.NoteA = a.NoteA; e.NoteB = a.NoteB; }
            return e;
        }

        void Continue(CardBattle b)
        {
            var step = b.Pending;
            for (; step.At < step.Acts.Count; step.At++)
            {
                var a = step.Acts[step.At];
                var f = a.Fighter;
                if (!f.Up || a.Clashed) continue;
                if (f.Broken) Row(b, a, CardOutcome.Failure, CardDetail.Interrupted);
                else if (a.Use == CardUse.Guard) Row(b, a, CardOutcome.Success).Kind = f.Guard;
                else if (a.Use == CardUse.AttackWeb)
                { // somebody with a gun uses the fists, no bullet
                    f.Web = Math.Max(0, f.Web - (a.Kind == CardKind.Shoot ? R.Fists : f.Damage) * (a.Heavy ? R.Heavy : 1));
                    Row(b, a, CardOutcome.Hit, f.Web > 0 ? CardDetail.WebLeft : CardDetail.WebDestroyed).Value = f.Web;
                }
                else if (f.Web > 0 && (a.Use == CardUse.Evade || a.Use == CardUse.Move)) Row(b, a, CardOutcome.Failure, CardDetail.StuckInWeb); // it landed earlier in this step
                else if (a.Use == CardUse.Evade) { f.Evading = true; Row(b, a, CardOutcome.Success); }
                else if (a.Use == CardUse.Move)
                {
                    if (a.Dir == 0) continue;
                    f.Moving = true;
                    step.Movers.Add(a);
                    Row(b, a, CardOutcome.Success).Value = a.Dir;
                }
                else if (a.Use == CardUse.Attack)
                {
                    if (!b.Fighters[a.Target].Up && f.Side == 0)
                    {
                        var choices = new List<int>();
                        foreach (var x in b.Fighters) if (InReach(b, f, x, a.Kind)) choices.Add(x.Index);
                        if (choices.Count > 0)
                        {
                            if (!b.IsPreview)
                            {
                                b.Retarget = new CardRetarget { Fighter = f.Index, Kind = a.Kind, Heavy = a.Heavy, Choices = choices };
                                return;
                            }
                            a.Target = choices[0];
                            Say(b, CardEvent.Retargets, f, a.Target);
                        }
                    }
                    if (b.Watch == f.Index) { b.SeenTarget = a.Target; b.Seen = b.Clone(); }
                    Attack(b, a);
                    LetGo(b);
                }
            }
            b.Pending = null;
            b.Retarget = null;
            FinishMoves(b, step.Movers);
            foreach (var f in b.Fighters)
            {
                if (!f.Up) continue;
                if (f.Side == 0) FinishParty(b, f, step);
                else if (f.Set != null) f.At++;
                f.Plan = null; f.Guard = CardKind.None; f.Evading = f.Moving = false;
            }
            b.Step++;
            bool party = false, foes = false;
            foreach (var f in b.Fighters) if (f.Up) { if (f.Side == 0) party = true; else foes = true; }
            if (!party) b.Result = CardResult.Defeat;
            else if (!foes) b.Result = CardResult.Victory;
        }

        /// <summary>Moves finish together, faster ones first. Whoever is blocked by then has lost the card</summary>
        void FinishMoves(CardBattle b, List<CardAct> movers)
        {
            if (movers.Count == 0) return;
            var arrived = new List<int>[R.Columns];
            for (bool again = true; again;)
            {
                again = false;
                foreach (var a in movers)
                {
                    var f = a.Fighter;
                    if (a.Done || f.Web > 0 || !f.Able || Wall(b, f, a.Dir) || InGrapple(b, f)) continue;
                    a.Done = again = true;
                    if (f.Fleeing && f.Pos + a.Dir >= R.Columns) { f.Fled = true; Say(b, CardEvent.GetsAway, f); continue; }
                    f.Pos = Math.Max(0, Math.Min(R.Columns - 1, f.Pos + a.Dir));
                    f.Moved = true;
                    if (arrived[f.Pos] == null) arrived[f.Pos] = new List<int>();
                    arrived[f.Pos].Add(f.Index);
                }
            }
            for (int i = 0; i < arrived.Length; i++)
            {
                if (arrived[i] == null) continue;
                var e = Say(b, CardEvent.Moved, null);
                e.Value = i; e.Who = arrived[i];
            }
            foreach (var a in movers) if (!a.Done && a.Fighter.Able) Say(b, CardEvent.Blocked, a.Fighter);
        }

        void FinishParty(CardBattle b, CardFighter f, CardStep step)
        {
            if (f.Broken) { f.Search = CardSearchState.None; return; }
            CardAct own = null;
            foreach (var a in step.Acts) if (a.Fighter == f) { own = a; break; }
            bool moved = own != null && own.Use == CardUse.Move && own.Done;
            if ((f.Dodged || moved) && f.Hand.Count > 0 && f.Search == CardSearchState.None) f.Search = CardSearchState.Pay;
            if (own == null) return;
            if (own.Use == CardUse.Reload)
            {
                if (!f.WasHit) f.Ammo = f.Weapon.Mag;
                Row(b, own, f.WasHit ? CardOutcome.Failure : CardOutcome.Success, f.WasHit ? CardDetail.ReloadInterrupted : CardDetail.Reloaded).Value = f.Ammo;
            }
            char next = own.Use == CardUse.Attack || own.Use == CardUse.Guard ? ComboNext(f, own.Card) : CardKind.None;
            if (next != CardKind.None)
            {
                f.Chained = true;
                f.Hand.Add(new Card(LaterID(b, f, 1), next, CardFrom.Combo));
                b.Combos++;
            }
            var s = own.Search; // planned together with the move, evade or grab
            if (s != null && !Search(b, f, s.Kind, s.Discard, true)) Say(b, CardEvent.NoSearch, f).Kind = s.Kind;
        }

        /// <summary>Can f attack x with this kind of card, not looking at the hand?</summary>
        public bool InReach(CardBattle b, CardFighter f, CardFighter x, char kind)
        {
            if (!IsFoe(f, x) || InGrapple(b, f) && !Linked(f, x)) return false;
            int d = Dist(f, x);
            if (d > ReachOf(f, kind) || d < NearOf(f, kind) && !Strikes(b, f, kind)) return false;
            return kind != CardKind.Charge || d == 0 || !Barred(b, f, Math.Sign(x.Pos - f.Pos));
        }

        /// <summary>The player picked a new target for the attack that is waiting</summary>
        public bool Retarget(CardBattle b, int target)
        {
            if (b.Retarget == null || b.Pending == null || !b.Retarget.Choices.Contains(target)) return false;
            b.Pending.Acts[b.Pending.At].Target = target;
            b.Retarget = null;
            Continue(b);
            return true;
        }

        /// <summary>An attack that did nothing. Ends the combo of an enemy</summary>
        static CardLog Fail(CardBattle b, CardAct a, CardDetail detail, CardOutcome result = CardOutcome.Miss)
        {
            var f = a.Fighter;
            bool lost = false;
            if (f.Side == 1 && f.Set != null) { lost = f.Set.Parts.Length > f.At + 1; f.At = 99; }
            var e = Row(b, a, result, detail);
            e.ComboLost = lost;
            return e;
        }

        void Attack(CardBattle b, CardAct a)
        {
            var f = a.Fighter;
            var t = b.Fighters[a.Target];
            var d = Lib.Card(a.Kind);
            if (!t.Up) { Fail(b, a, CardDetail.AlreadyDown, CardOutcome.Failure); return; }
            bool grapple = InGrapple(b, f);
            if (grapple && !Linked(f, t)) { Fail(b, a, CardDetail.HeldBack, CardOutcome.Failure); return; }
            if (Dist(f, t) > ReachOf(f, a.Kind)) { Fail(b, a, CardDetail.OutOfReach); return; }
            bool fists = Strikes(b, f, a.Kind);
            if (!fists && Dist(f, t) < NearOf(f, a.Kind)) { Fail(b, a, CardDetail.TooClose); return; }
            if (!fists && a.Kind == CardKind.Shoot)
            {
                if (f.Ammo < 1) { Fail(b, a, CardDetail.NoBullets, CardOutcome.Failure); return; }
                f.Ammo--; // only now: whoever is interrupted before still has the bullet
            }
            if (fists || a.Kind == CardKind.Grapple && grapple)
            { // already in it: everything at once, nothing guards or evades that, and it earns nothing
                bool any = false;
                foreach (var h in f.Hits) if (t.Up && Hurt(b, a, t, h.Damage, false, h.ID)) any = true;
                if (!any) Fail(b, a, CardDetail.StoppedByArmor, CardOutcome.Blocked);
                return;
            }
            if (a.Kind == CardKind.Charge || a.Kind == CardKind.Pounce)
            {
                if (f.Web > 0) { Fail(b, a, CardDetail.StuckInWeb, CardOutcome.Failure); return; }
                if (Dist(f, t) > 0 && Barred(b, f, Math.Sign(t.Pos - f.Pos))) { Fail(b, a, CardDetail.EnemyInTheWay, CardOutcome.Blocked); return; }
                f.Pos = t.Pos;
            }
            if (Clash(b, a, t)) return;
            if (t.Evading && !t.Broken) { t.Dodged = true; Fail(b, a, CardDetail.Evaded); return; }
            if (!t.Broken && t.Guard != CardKind.None && t.Guard == d.Type) { Guarded(b, a, t); return; }
            if (!t.Broken && TrackOf(f, a.Kind, a.Heavy) < (t.Moving ? R.MoveEvasion : 0)) { Fail(b, a, t.Moving ? CardDetail.DodgedByMove : CardDetail.LowTracking); return; }
            if (a.Kind == CardKind.Web)
            {
                if (t.Weight > R.WebHolds) { Fail(b, a, CardDetail.TooHeavyForWeb, CardOutcome.Blocked); return; }
                t.Web = R.Web;
                Row(b, a, CardOutcome.Hit, CardDetail.CaughtInWeb);
                return;
            }
            int dmg = R.Stone;
            if (a.Kind != CardKind.Stone) Numbers(f, t, a.Kind, a.Heavy, false, out dmg, out _, out _, out _);
            if (!Hurt(b, a, t, dmg, a.Kind == CardKind.Grapple)) { Fail(b, a, CardDetail.StoppedByArmor, CardOutcome.Blocked); return; }
            if (t.Up && a.Kind == CardKind.Grapple && !TakesHold(b, f, t)) Say(b, CardEvent.TooLight, f, t.Index);
            else if (t.Up && (a.Kind == CardKind.Grapple || a.Kind == CardKind.Pounce && t.Broken))
            {
                f.Hold = t.Index;
                if (t.Broken) Say(b, CardEvent.Pins, f, t.Index);
            }
            Earn(f, a);
        }

        /// <summary>What a hit pays. Projectiles and guns earn nothing</summary>
        void Earn(CardFighter f, CardAct a)
        {
            if (f.Side == 1) { if (a.Kind != CardKind.Stone && a.Kind != CardKind.Arrow) f.Landed++; return; }
            if (a.Kind == CardKind.Grapple) { f.Search = CardSearchState.Free; return; }
            if (a.Kind == CardKind.Charge || a.Kind == CardKind.Shoot) return;
            if (ComboNext(f, a.Card) != CardKind.None) return; // the follow-up comes at the end of the step, hit or not
            if (a.Kind != CardKind.Finisher && a.Kind != CardKind.Execution) f.Gains.Add(a.Kind);
            else if (f.Weapon.Next.Count > 0) f.Gains.Add(f.Weapon.Next[0].From);
        }

        /// <summary>true = the attack ends here</summary>
        bool Clash(CardBattle b, CardAct a, CardFighter t)
        {
            if (b.Pending == null || t.Broken) return false;
            var f = a.Fighter;
            CardAct o = null;
            for (int i = b.Pending.At + 1; i < b.Pending.Acts.Count; i++)
            {
                var x = b.Pending.Acts[i];
                if (x.Fighter == t && x.Use == CardUse.Attack && x.Target == f.Index) { o = x; break; }
            }
            if (o == null || !Clashes(f, a.Kind, f.Trade, t, o.Kind)) return false;
            if (a.Heavy == o.Heavy)
            {
                int n = Math.Min(f.Posture, R.ClashPosture), m = Math.Min(t.Posture, R.ClashPosture);
                a.Clashed = o.Clashed = true;
                Row(b, a, CardOutcome.Clash, CardDetail.Clash).OwnPosture = n;
                Row(b, o, CardOutcome.Clash, CardDetail.Clash).OwnPosture = m;
                LosePosture(b, f, n);
                LosePosture(b, t, m);
                return true;
            }
            var plain = o.Heavy ? a : o;
            plain.Clashed = true;
            Row(b, plain, CardOutcome.Blocked, CardDetail.KnockedAside);
            return o.Heavy;
        }

        /// <summary>A guard that worked pays off like a hit, once per step</summary>
        void Guarded(CardBattle b, CardAct a, CardFighter t)
        {
            var f = a.Fighter;
            int back = 0;
            if (t.Side == 1)
            {
                if (!t.GuardPaid) { t.GuardPaid = true; t.Landed++; }
            }
            else if (t.GuardCard != null && !t.GuardPaid)
            {
                t.GuardPaid = true;
                if (ComboNext(t, t.GuardCard) == CardKind.None) t.Gains.Add(t.GuardCard.Kind);
                back = Math.Min(R.GuardPosture, t.MaxPosture - t.Posture); // enemies get theirs when they raise it
                t.Posture += back;
            }
            int loss = f.Skill >= 1 ? 0 : Math.Min(f.Posture, R.GuardedPosture);
            var e = Fail(b, a, CardDetail.Guarded, CardOutcome.Blocked);
            e.OwnPosture = loss; e.Back = back;
            LosePosture(b, f, loss);
        }

        /// <summary>
        /// Does a grab hold? Somebody standing free needs more than half their weight on them, counting everyone who grabs them in the same step.<br/>
        /// Whoever is broken or already in a grapple, also as the one holding, can be grabbed by anyone. Beasts hold with their teeth
        /// </summary>
        static bool TakesHold(CardBattle b, CardFighter f, CardFighter t)
        {
            f.Tried = t.Index;
            if (t.Broken || InGrapple(b, t) || f.Foe != null && f.Foe.Beast) return true;
            int weight = 0;
            foreach (var x in b.Fighters) if (x.Side == f.Side && x.Able && x.Tried == t.Index) weight += x.Weight;
            if (weight * 2 <= t.Weight) return false;
            foreach (var x in b.Fighters) if (x.Side == f.Side && x.Able && x.Tried == t.Index) x.Hold = t.Index;
            return true;
        }

        static void LetGo(CardBattle b)
        {
            foreach (var f in b.Fighters) if (f.Hold >= 0 && (!f.Able || !b.Fighters[f.Hold].Up)) f.Hold = -1;
        }

        /// <summary>false = armor stopped it</summary>
        bool Hurt(CardBattle b, CardAct a, CardFighter t, int dmg, bool grab, string hitID = null)
        {
            if (!grab) dmg -= t.Armor;
            if (dmg < 1) return false;
            t.WasHit = true;
            Split(t, dmg, grab, out int po, out int hp);
            t.Hp = Math.Max(0, t.Hp - hp);
            var e = Row(b, a, CardOutcome.Hit, CardDetail.Damage);
            e.Hp = hp; e.Posture = po; e.Down = !t.Up; e.HitID = hitID;
            LosePosture(b, t, po);
            return true;
        }

        void LosePosture(CardBattle b, CardFighter t, int n)
        {
            if (!t.Able) return;
            t.Posture = Math.Max(0, t.Posture - n);
            if (t.Posture > 0) return;
            t.Broken = true;
            t.BrokenFor = R.BrokenRounds;
            if (t.Side == 0)
            {
                foreach (var c in t.Hand) Put(t, c);
                t.Hand.Clear();
                t.Gains.Clear();
            }
            else { t.Cards = 0; t.Landed = 0; t.At = 99; }
            Say(b, CardEvent.Breaks, t);
        }
    }
}
