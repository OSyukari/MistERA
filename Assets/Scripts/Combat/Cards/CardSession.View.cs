using System;
using System.Collections.Generic;
using CombatBoard;

namespace CardCombat
{
    public partial class CardSession
    {
        // the battle as it is drawn, set by View
        /// <summary>Everything as planned, with what the pointer is on</summary>
        List<CardStepPreview> timeline;
        /// <summary>Start of the step shown for the chosen ally, start and end of that step for everybody, and the end of everything planned</summary>
        CardBattle shown, before, after, end;
        /// <summary>The pointer adds an action to the step shown</summary>
        bool trying;
        CardUiCompare compare;

        /// <summary>Everything the screen shows now</summary>
        public CardScreen View()
        {
            LookAhead();
            var s = new CardScreen
            {
                FieldTitle = W.Ui("field"), FieldInfo = W.Ui("fieldInfo", "round", b.Round, "step", b.Step + slot + 1),
                TitleAllies = W.Ui("allies"), TitleOrder = W.Ui("order")
            };
            for (int i = 0; i < E.R.Columns; i++) s.Columns.Add(Column(i));
            int active = 0;
            foreach (var f in b.Fighters)
            {
                if (f.Side == 0) s.Allies.Add(Ally(f));
                else if (before.Fighters[f.Index].Up) { s.Enemies.Add(Enemy(f)); active++; }
            }
            foreach (var f in b.Fighters) if (f.Side == 1 && !before.Fighters[f.Index].Up) s.Enemies.Add(Enemy(f)); // the fallen last
            s.TitleEnemies = W.Ui("enemies", "n", active);

            s.Notice = b.Result == CardResult.Victory ? W.Ui("victory") : b.Result == CardResult.Defeat ? W.Ui("defeat")
                : b.Retarget != null ? W.Ui("retarget", "name", W.Name(b.Retarget.Fighter), "card", (b.Retarget.Heavy ? W.Heavy(b.Retarget.Kind) : "") + W.Card(b.Retarget.Kind)) : "";
            Steps(s);
            Hand(s.Hand);

            bool planning = Planning;
            if (planning) s.Go = Button(CardEngine.Done(b) ? "endRound" : "playRound", "go");
            s.Auto = Button("suggest", "auto", planning);
            s.Clear = Button("clearAll", "clearall", planning);
            s.Undo = Button("undo", "undo", planning && undo.Count > 0);
            bool over = CardEngine.CanResolve(b);
            s.Resolve = Button("resolve", "resolve", over, over ? "resolveTip" : "resolveNo");
            return s;
        }

        UiButton Button(string key, string command, bool enabled = true, string tip = "") { return new UiButton { Text = W.Ui(key), Command = command, Enabled = enabled, Tip = tip == "" ? "" : W.Ui(tip) }; }
        UiNote Note(string text, string kind = "", string tip = "") { return new UiNote { Text = text, Kind = kind, Tip = tip }; }

        #region looking ahead

        void LookAhead()
        {
            compare = null;
            trying = false;
            shown = Shown();
            if (!Planning)
            {
                timeline = new List<CardStepPreview>();
                before = after = end = b;
                if (b.Retarget != null && TryFoe(out int target) && b.Retarget.Choices.Contains(target)) compare = Compare(RetargetMatchup(target), W.Ui("retargetTo"));
                return;
            }
            var c = b;
            var p = Hovered();
            if (p != null)
            {
                if (p.Use == CardUse.Attack)
                {
                    var m = P.Matchup(shown, focus, p);
                    if (m != null) compare = Compare(m, W.Ui("step", "n", b.Step + slot + 1));
                }
                if (Fine(shown, p))
                {
                    trying = true;
                    c = b.Clone();
                    var plans = c.Fighters[focus].Plans;
                    while (plans.Count <= slot) plans.Add(null);
                    plans[slot] = p;
                }
            }
            timeline = P.Timeline(c, out end);
            before = slot == 0 ? b : slot < timeline.Count ? timeline[slot].Before : end;
            after = slot < timeline.Count ? timeline[slot].After : end;
        }

        bool TryFoe(out int target)
        {
            Split(hovered, out string word, out string rest);
            return int.TryParse(rest, out target) && word == "foe";
        }

        /// <summary>What a click on the thing under the pointer would plan, null = nothing</summary>
        CardPlan Hovered()
        {
            if (sel == null || sel.Picking || hovered == "" || shown.Fighters[focus].Find(sel.Card) == null) return null;
            Split(hovered, out string word, out string rest);
            switch (word)
            {
                case "foe": return !sel.Move && E.Lib.Card(shown.Fighters[focus].Find(sel.Card).Kind).Type != CardKind.None ? PlanFor(shown, CardUse.Attack, int.Parse(rest)) : null;
                case "col": return PlanFor(shown, CardUse.Move, -1, int.Parse(rest) - shown.Fighters[focus].Pos);
                case "use": return PlanFor(shown, (CardUse)Enum.Parse(typeof(CardUse), rest));
                default: return null;
            }
        }

        /// <summary>The attack that waits for a new target. Its card is gone already, so it is compared by hand</summary>
        CardMatchup RetargetMatchup(int target)
        {
            var r = b.Retarget;
            var f = b.Fighters[r.Fighter];
            var t = b.Fighters[target];
            var m = new CardMatchup { Fighter = f, Target = t, Card = new Card(-1, r.Kind), Heavy = r.Heavy || E.Lib.Card(r.Kind).Big, InGrapple = CardEngine.InGrapple(b, f), Pinned = CardEngine.Pinned(b, t) };
            m.Speed = f.Speed + E.SpeedOf(b, f, CardUse.Attack, r.Kind);
            E.Numbers(f, t, CardEngine.Strikes(b, f, r.Kind) ? CardKind.Grapple : r.Kind, r.Heavy, m.InGrapple, out m.Raw, out m.Net, out m.Posture, out m.Hp);
            m.Track = E.TrackOf(f, r.Kind, r.Heavy);
            m.Evasion = t.Moving ? E.R.MoveEvasion : 0;
            m.Misses = !t.Broken && m.Track < m.Evasion;
            m.EnemyGuard = t.Broken ? CardKind.None : t.Guard;
            m.Guarded = m.EnemyGuard != CardKind.None && m.EnemyGuard == E.Lib.Card(r.Kind).Type;
            m.Breaks = !t.Broken && !m.Misses && m.Posture >= t.Posture && m.Net > 0 && !m.Guarded;
            m.Dist = CardEngine.Dist(f, t);
            m.Reach = E.ReachOf(f, r.Kind);
            return m;
        }

        CardUiCompare Compare(CardMatchup m, string title)
        {
            var f = m.Fighter;
            var t = m.Target;
            char k = m.Card.Kind;
            bool heavyNamed = m.Heavy && !E.Lib.Card(k).Big;
            var c = new CardUiCompare { Title = $"{title}: {W.Name(f.Index)} ({(heavyNamed ? W.Heavy(k) : "")}{W.Card(k)}) → {W.Name(t.Index)}" };

            var l = new List<string> { $"<b>{W.Ui("attacker", "name", W.Name(f.Index))}</b>" };
            string speed = W.Ui("cSpeed", "n", m.Speed);
            if (m.Speed != f.Speed) speed += W.Ui("cCard", "n", CardWords.Signed(m.Speed - f.Speed));
            l.Add(speed);
            string damage = W.Ui("cDamage", "n", m.Raw);
            if (m.Heavy) damage += W.Ui("cTimes", "n", E.R.Heavy);
            if (t.Foe != null && t.Foe.Bones && (k == CardKind.Thrust || k == CardKind.Shoot && !f.Weapon.Blunt)) damage += W.Ui("cBones");
            l.Add(damage);
            l.Add(W.Ui("cTrack", "n", CardWords.Signed(m.Track), "reach", m.Reach, "dist", m.Dist));
            if (m.Exchange) l.Add(W.Ui("cExchange", "a", CardWords.Signed(m.OwnSpeed), "b", CardWords.Signed(m.FoeSpeed)) + W.Ui(m.OwnSpeed > m.FoeSpeed ? "cFirst" : m.OwnSpeed < m.FoeSpeed ? "cSecond" : m.Clash ? "cClash" : "cBoth"));
            if (m.NextCombo != CardKind.None) l.Add(W.Ui("cCombo", "card", W.Short(m.NextCombo)));
            if (m.ExpertGuard != CardKind.None) l.Add(W.Ui("cGuards", "card", W.Short(m.ExpertGuard)));
            c.Left = string.Join("\n", l);

            l.Clear();
            l.Add($"<b>{W.Ui("defender", "name", W.Name(t.Index))}</b>");
            l.Add(W.Ui("cBody", "hp", $"{t.Hp}/{t.MaxHp}", "po", $"{t.Posture}/{t.MaxPosture}"));
            l.Add(W.Ui("cWeight", "n", t.Weight, "own", f.Weight));
            l.Add(W.Ui("cArmor", "n", t.Armor, "eva", t.Broken ? W.Ui("cNoDodge") : m.Evasion.ToString()));
            l.Add(W.Ui("cGuard", "guard", m.EnemyGuard == CardKind.None ? W.Ui("cNone") : W.Short(m.EnemyGuard)));
            l.Add(W.Ui("cState", "state", W.Ui(m.Pinned ? "sPinned" : t.Broken ? "sBroken" : CardEngine.InGrapple(shown, t) ? "sGrapple" : "sStanding")));
            c.Right = string.Join("\n", l);

            string breaks = m.Breaks ? " → " + W.Ui("vBreaks") : "";
            if (m.Why != CardWhy.None) c.Verdict = W.Ui("vCannot", "why", W.Why(m.Why));
            else if (b.Retarget == null)
            { // played through: what the steps show as well
                var rows = new List<string>();
                foreach (var e in m.Rows) rows.Add(e.Detail == CardDetail.Interrupted ? W.Ui("vInterrupted") : W.Detail(e));
                string text = rows.Count == 0 ? W.Ui("vFalls") : (m.OtherTarget ? W.Ui("vOther", "name", W.Name(t.Index)) : "") + string.Join(" · ", rows);
                c.Good = m.Hits;
                c.Verdict = W.Ui(m.Hits ? "vHits" : "vMisses", "text", text) + (m.Hits ? breaks : "");
            }
            else if (m.Guarded) c.Verdict = W.Ui("vMisses", "text", W.Query("card_detail_Guarded"));
            else if (m.Misses) c.Verdict = W.Ui("vMisses", "text", W.Query("card_detail_LowTracking"));
            else if (m.Net < 1) c.Verdict = W.Ui("vMisses", "text", W.Query("card_detail_StoppedByArmor"));
            else
            {
                c.Good = true;
                c.Verdict = W.Ui("vHits", "text", W.Detail(new CardLog { Detail = CardDetail.Damage, Hp = m.Hp, Posture = m.Posture })) + breaks;
            }
            return c;
        }

        #endregion
        #region battlefield

        CardUiColumn Column(int i)
        {
            var c = new CardUiColumn { Name = W.Ui("column", "n", i + 1) };
            if (sel != null && Planning && Math.Abs(i - shown.Fighters[focus].Pos) == 1 && Fine(shown, PlanFor(shown, CardUse.Move, -1, i - shown.Fighters[focus].Pos)))
            {
                c.Command = "col:" + i;
                c.Note = W.Ui("moveHere");
            }
            foreach (var f in before.Fighters) if (f.Pos == i && !f.Fled) c.Tokens.Add(Token(f, false));
            foreach (var f in before.Fighters)
            {
                var g = after.Fighters[f.Index];
                if (f.Up && f.Pos != i && g.Pos == i) c.Tokens.Add(Token(g, true));
            }
            return c;
        }
        CardUiToken Token(CardFighter f, bool ghost)
        {
            return new CardUiToken { Id = f.Index, Name = W.Name(f.Index), Ally = f.Side == 0, Down = !f.Up, Broken = f.Broken, Ghost = ghost, Alone = Alone(f.Index) };
        }
        /// <summary>On their own once everything planned is done: whom enemies near them pick first in the next round</summary>
        bool Alone(int index)
        {
            var f = end.Fighters[index];
            if (b.Result != CardResult.Ongoing || f.Side != 0 || !f.Up || !CardEngine.Apart(end, f)) return false;
            foreach (var x in end.Fighters) if (x != f && x.Side == 0 && x.Up) return true;
            return false;
        }

        #endregion
        #region characters

        CardUiFighter Fighter(CardFighter f)
        {
            var x = before.Fighters[f.Index];
            var y = after.Fighters[f.Index];
            var u = new CardUiFighter { Id = f.Index, Ally = f.Side == 0, Name = W.Name(f.Index), Down = !x.Up, Command = (f.Side == 0 ? "focus:" : "foe:") + f.Index };
            u.Place = W.Ui("place", "speed", f.Speed, "col", x.Pos == y.Pos ? (x.Pos + 1).ToString() : $"{x.Pos + 1} → {y.Pos + 1}");
            u.Bars.Add(new CardUiBar { Label = W.Ui("hp"), Value = x.Hp, To = y.Hp, Max = x.MaxHp });
            u.Bars.Add(new CardUiBar { Label = W.Ui("posture"), Value = x.Posture, To = y.Posture, Max = x.MaxPosture });
            return u;
        }

        void Grip(CardUiFighter u, CardFighter f)
        {
            var by = new List<string>();
            foreach (var x in before.Fighters) if (x.Up && x.Hold == f.Index) by.Add(W.Name(x.Index));
            string kind = f.Side == 0 ? "bad" : "good";
            if (by.Count > 0) u.Marks.Add(Note(W.Ui(CardEngine.Pinned(before, f) ? "pinnedBy" : "grabbedBy", "names", string.Join(W.Ui("comma"), by)), kind, W.Ui("grappleTip")));
            else if (f.Hold >= 0) u.Marks.Add(Note(W.Ui("holds", "name", W.Name(f.Hold)), kind, W.Ui("grappleTip")));
        }
        void Broken(CardUiFighter u, CardFighter f)
        {
            string how = CardEngine.Pinned(before, f) ? "brokenPinned" : f.BrokenFor > 1 ? "brokenNext" : "brokenNow";
            u.Marks.Add(Note(W.Ui(how), f.Side == 0 ? "bad" : "good", W.Ui("brokenTip")));
        }

        CardUiFighter Ally(CardFighter f)
        {
            var u = Fighter(f);
            var x = before.Fighters[f.Index];
            bool open = u.Open = focus == f.Index && Planning;
            var at = open ? shown.Fighters[f.Index] : x;
            u.Stats = W.Ui("statsAlly", "weapon", W.Weapon(f.Weapon), "dmg", f.Damage, "armor", f.Armor, "kg", f.Weight, "cards", f.Hand.Count);
            if (f.Weapon.Mag > 0) u.Stats += W.Ui("ammo", "n", at.Ammo, "max", f.Weapon.Mag);
            if (at.Moved) u.Stats += W.Ui("moved");
            u.StatsTip = Combos(f);
            if (!x.Up) return u;
            if (Alone(f.Index)) u.Marks.Add(Note(W.Ui("alone"), "warn", W.Ui("aloneTip", "name", u.Name)));
            if (!open && Planning && f.Able && CanSearch(f)) u.Marks.Add(Note(W.Ui("canSearch"), "good", W.Ui("canSearchTip")));
            if (x.Web > 0) u.Marks.Add(Note(W.Ui("web", "n", x.Web), "bad", W.Ui("webTip")));
            Grip(u, x);
            if (x.Broken) { Broken(u, x); return u; }
            if (f.Broken) return u;
            int count = Math.Max(f.Plans.Count + (f.Hand.Count > 0 ? 1 : 0), Math.Max(1, EnemySteps()));
            if (open) count = Math.Max(count, slot + 1);
            for (int i = 0; i < count; i++)
            {
                var p = i < f.Plans.Count ? f.Plans[i] : null;
                u.Slots.Add(new UiButton { Text = W.Ui("slot", "n", b.Step + i + 1, "plan", PlanText(p)), Command = $"slot:{f.Index}:{i}", On = open && slot == i, Enabled = Planning });
            }
            return u;
        }
        /// <summary>Steps the enemies still have in this round</summary>
        int EnemySteps()
        {
            int most = 0;
            foreach (var f in b.Fighters) if (f.Side == 1 && f.Able && f.Set != null) most = Math.Max(most, f.Set.Parts.Length - f.At);
            return most;
        }
        /// <summary>The combo of the weapon, for somebody trained</summary>
        string Combos(CardFighter f)
        {
            if (f.Skill < 1 || f.Weapon.Next.Count == 0) return f.Weapon.Gun ? "" : W.Ui("novice");
            var l = new List<string>();
            foreach (var x in f.Weapon.Next) l.Add($"{W.Short(x.From)} → {W.Short(x.To)}");
            return W.Ui("combos", "list", string.Join(" · ", l));
        }
        string PlanText(CardPlan p)
        {
            if (p == null) return "—";
            string s;
            switch (p.Use)
            {
                case CardUse.Pass: return W.Ui("pass");
                case CardUse.Reload: s = W.Ui("reload"); break;
                case CardUse.AttackWeb: s = (p.Extra >= 0 ? W.Heavy(CardKind.None) : "") + W.Ui("cut"); break;
                case CardUse.Guard: s = W.Ui("guardAgainst", "kind", W.Short(E.Lib.Card(p.Kind).Guard)); break;
                case CardUse.Evade: s = W.Ui("evade"); break;
                case CardUse.Move: s = W.Ui("move") + (p.Dir > 0 ? " →" : " ←"); break;
                default: s = W.Attack(p.Kind, p.Extra >= 0, p.Target) + (p.Trade ? W.Ui("tradeNote") : ""); break;
            }
            return p.Search == null ? s : s + W.Ui("searchNote", "card", W.Short(p.Search.Kind));
        }

        CardUiFighter Enemy(CardFighter f)
        {
            var u = Fighter(f);
            var x = before.Fighters[f.Index];
            u.Retarget = b.Retarget != null && b.Retarget.Choices.Contains(f.Index);
            u.CanTarget = u.Retarget || Planning && sel != null && Fine(shown, PlanFor(shown, CardUse.Attack, f.Index));
            u.Stats = W.Ui("statsEnemy", "dmg", f.Damage, "armor", f.Armor, "kg", f.Weight, "cards", x.Landed > 0 ? $"{x.Cards} +{x.Landed}" : x.Cards.ToString());
            if (!x.Up) { u.Marks.Add(Note(W.Ui(x.Fled ? "escaped" : "isDown"), "dim")); return u; }
            Trait(u, f.Foe.Bones, "bones");
            Trait(u, f.Foe.Clumsy, "clumsy");
            Trait(u, f.Foe.Ambush, "ambush");
            Trait(u, f.Foe.Leader, "leader");
            if (x.Web > 0) u.Marks.Add(Note(W.Ui("web", "n", x.Web), "good", W.Ui("webTip")));
            Grip(u, x);
            if (x.Broken) { Broken(u, x); return u; }
            if (x.Fleeing) u.Marks.Add(Note(W.Ui("fleeing"), "good"));
            else if (x.Set == null) u.Marks.Add(Note(W.Ui("waits"), "dim"));
            else u.Marks.Add(Note("→ " + W.Name(x.Target), "", W.Ui("targetTip")));
            if (x.Set == null) return u;
            if (x.At > x.Set.Parts.Length) u.Marks.Add(Note(W.Ui("stopped"), "good", W.Ui("stoppedTip")));
            for (int i = 0; i < x.Set.Parts.Length; i++) u.Steps.Add(Note(i == x.At ? $"<b><u>{StepName(x.Set.Parts[i])}</u></b>" : StepName(x.Set.Parts[i]), i < x.At ? "off" : "kind_" + StepKind(x.Set.Parts[i])));
            return u;
        }
        void Trait(CardUiFighter u, bool has, string key) { if (has) u.Marks.Add(Note(W.Ui("t_" + key), "warn", W.Ui("t_" + key + "Tip"))); }
        static char StepKind(string x) { return x == "B" ? CardKind.Move : x[x.Length - 1]; }
        string StepName(string x)
        {
            if (x == "B") return W.Ui("moveBack");
            char k = x[x.Length - 1];
            return x[0] == 'g' ? W.Ui("guardAgainst", "kind", W.Short(k)) : (x[0] == 'h' ? W.Heavy(k) : "") + W.Short(k);
        }

        #endregion
        #region steps

        void Steps(CardScreen s)
        {
            bool placed = false;
            for (int i = 0; i < timeline.Count; i++)
            {
                var u = new CardUiStep { Title = W.Ui("step", "n", b.Step + i + 1), Hint = W.Ui(i == 0 ? "stepFirst" : "stepNext"), Command = "step:" + i, Open = i == slot };
                foreach (var e in timeline[i].Log)
                {
                    var r = Row(e);
                    if (trying && !placed && i == slot && e.Event == CardEvent.Action && e.Fighter == focus) { placed = r.Hot = true; r.Compare = compare; }
                    u.Rows.Add(r);
                }
                if (u.Rows.Count == 0) u.Rows.Add(EventRow(W.Ui("nothing")));
                s.Steps.Add(u);
            }
            if (!placed) s.Compare = compare;
            if (timeline.Count == 0 && Planning) s.Steps.Add(new CardUiStep { Title = W.Ui("noSteps"), Hint = W.Ui("noStepsHint") });

            // what was played, newest first
            for (int last = b.Log.Count - 1; last >= 0;)
            {
                int first = last;
                while (first > 0 && b.Log[first - 1].Round == b.Log[last].Round && b.Log[first - 1].Step == b.Log[last].Step) first--;
                var u = new CardUiStep { Title = W.Ui("played", "round", b.Log[last].Round, "step", b.Log[last].Step) };
                for (int i = first; i <= last; i++) u.Rows.Add(Row(b.Log[i]));
                s.Steps.Add(u);
                last = first - 1;
            }
        }
        static CardUiRow EventRow(string text) { return new CardUiRow { System = true, Text = text }; }
        CardUiRow Row(CardLog e)
        {
            if (e.Event != CardEvent.Action) return EventRow(W.Event(e));
            var r = new CardUiRow
            {
                Ally = b.Fighters[e.Fighter].Side == 0, Speed = CardWords.Signed(e.Speed), Owner = W.Name(e.Fighter), Text = W.Action(e),
                Result = e.Result.ToString(), ResultText = W.Query("card_result_" + e.Result)
            };
            string d = W.Detail(e), n = W.Note(e);
            if (d != "") r.Messages.Add(d);
            if (n != "") r.Messages.Add(n);
            return r;
        }

        #endregion
        #region hand

        void Hand(CardUiHand h)
        {
            if (!Planning) { h.Hint = b.Retarget != null ? W.Ui("pickTarget") : W.Ui("over"); h.HintKind = b.Retarget != null ? "warn" : "dim"; return; }
            if (focus < 0 || !Focused.Up) { h.Hint = W.Ui("pickAlly"); h.HintKind = "dim"; return; }
            var f = Focused;
            var x = shown.Fighters[focus];
            h.Name = W.Name(focus);
            Actions(h, f, x);
            Searches(h, f, x);
            foreach (var c in x.Hand) h.Cards.Add(CardOf(f, x, c));
            if (x.Hand.Count == 0) h.Empty = W.Ui(x.Able ? "noCards" : "handLost");

            h.ExtraTitle = W.Ui(f.Extra.Count > 0 ? "extra" : "extraNone");
            for (int i = 0; i < f.Extra.Count; i++)
            {
                char k = f.Extra[i];
                if (f.Extra.IndexOf(k) != i) continue;
                int n = 0;
                foreach (char o in f.Extra) if (o == k) n++;
                h.Extra.Add(new UiButton
                {
                    Text = W.Short(k) + (n > 1 ? " ×" + n : ""), Tip = CardTip(f, k) + "\n" + W.Ui("extraTip"), Command = "swap:" + k, On = swapIn == k, Enabled = f.Able && f.Hand.Count > 0
                });
            }
            h.Pile = f.Pile.Count.ToString();
            h.PileText = W.Ui("pile", "used", f.Used.Count);
            if (f.Gains.Count == 0) return;
            var gains = new List<string>();
            foreach (char k in f.Gains) gains.Add("+ " + W.Short(k));
            h.Gains = W.Ui("gains") + "\n" + string.Join("\n", gains);
        }

        void Hint(CardUiHand h, string text, string kind = "") { h.Hint = text; h.HintKind = kind; }

        void Actions(CardUiHand h, CardFighter f, CardFighter x)
        {
            var l = h.Actions;
            if (swapIn != CardKind.None) { Hint(h, W.Ui("swapHint", "card", W.Card(swapIn))); l.Add(Button("cancel", "swap:")); return; }
            if (!x.Able) { Hint(h, W.Ui("brokenAt", "n", b.Step + slot + 1), "bad"); return; }
            var c = sel == null ? null : x.Find(sel.Card);
            if (c == null)
            {
                Hint(h, W.Ui("stepHint", "n", b.Step + slot + 1), "dim");
                l.Add(Button("pass", "pass"));
                if (slot < f.Plans.Count && f.Plans[slot] != null) l.Add(Button("clearStep", "clear"));
                return;
            }
            if (sel.Picking) { Hint(h, W.Ui(sel.Move ? "pickSecond" : "pickDiscard")); l.Add(Button("cancel", "second:none")); return; }
            if (sel.Move) { Hint(h, W.Ui("pickColumn")); l.Add(Button("cancel", "second:none")); return; }

            var d = E.Lib.Card(c.Kind);
            bool more = x.Hand.Count > 1, second = sel.Extra >= 0;
            if (d.Guard != CardKind.None) l.Add(new UiButton { Text = W.Ui("guard"), Tip = W.Ui("guardTip", "kind", W.Short(d.Guard)), Command = "use:" + CardUse.Guard });
            if (c.Kind == CardKind.Move) l.Add(Use("evade", CardUse.Evade, "evadeTip"));
            if (d.Type != CardKind.None && !d.Big && c.Kind != CardKind.Grapple && more)
            {
                bool shot = c.Kind == CardKind.Shoot;
                l.Add(new UiButton { Text = W.Ui(shot ? "aimButton" : "heavyButton"), Tip = W.Ui(shot ? "aimTip" : "heavyTip"), Command = second ? "second:none" : "second:heavy", On = second });
            }
            if (x.Web > 0) l.Add(Use("cut", CardUse.AttackWeb, "cutTip"));
            if (f.Weapon.Mag > 0)
            {
                var r = Use("reload", CardUse.Reload, "reloadTip");
                if (second) r.Enabled = false;
                l.Add(r);
            }
            if (c.Kind != CardKind.Move && more && !second && x.Web == 0) l.Add(new UiButton { Text = W.Ui("moveButton"), Tip = W.Ui("moveTip"), Command = "second:move" });
            if (CardKind.IsBlade(c.Kind)) l.Add(new UiButton { Text = W.Ui(f.Skill > 0 && !sel.Trade ? "clash" : "trade"), Tip = f.Skill > 0 ? W.Ui("clashTip", "n", E.R.ClashPosture) : W.Ui("clashNo"), Command = "trade", Enabled = f.Skill > 0 });

            if (d.Type == CardKind.None) { Hint(h, W.Ui("pickColumn")); return; }
            var why = CardWhy.NoTarget;
            foreach (var t in shown.Fighters)
            {
                if (t.Side == 0 || !t.Up) continue;
                var no = E.Why(shown, x, PlanFor(shown, CardUse.Attack, t.Index));
                if (no == CardWhy.None) { Hint(h, W.Ui("pickEnemy")); return; }
                if (why == CardWhy.NoTarget) why = no;
            }
            Hint(h, W.Ui("noEnemy", "why", W.Why(why)), "warn");
        }
        /// <summary>Disabled with the reason if it is not possible</summary>
        UiButton Use(string key, CardUse use, string tip)
        {
            var no = E.Why(shown, shown.Fighters[focus], PlanFor(shown, use));
            return new UiButton { Text = W.Ui(key), Tip = no == CardWhy.None ? W.Ui(tip) : W.Why(no), Command = "use:" + use, Enabled = no == CardWhy.None };
        }

        void Searches(CardUiHand h, CardFighter f, CardFighter x)
        {
            var planned = slot > 0 && slot <= f.Plans.Count ? f.Plans[slot - 1] : null;
            if (planned != null && planned.Search != null)
            {
                h.SearchHint = W.Ui("searchPlanned", "card", W.Card(planned.Search.Kind));
                h.Search.Add(Button("unsearch", "unsearch"));
                return;
            }
            if (!CanSearch(x) || slot > 0 && planned == null) return;
            bool free = x.Search == CardSearchState.Free;
            if (!free && !searching) h.Search.Add(Button("searchButton", "searching:on", true, "searchTip"));
            else
            {
                bool ready = free || searchCard >= 0;
                h.SearchHint = W.Ui(free ? "searchFree" : ready ? "searchPick" : "searchDiscard");
                if (ready) foreach (char k in E.R.Search) if (E.CanSearch(x, k)) h.Search.Add(new UiButton { Text = W.Short(k), Tip = CardTip(f, k), Command = "search:" + k });
                if (!free) { h.Search.Add(Button("cancel", "searching:off")); return; }
            }
            if (slot == 0) h.Search.Add(Button("skip", "skip"));
        }

        CardUiCard CardOf(CardFighter f, CardFighter x, Card c)
        {
            var p = slot < f.Plans.Count ? f.Plans[slot] : null;
            bool planned = p != null && p.Use != CardUse.Pass && p.Card == c.ID;
            bool cost = p != null && p.Extra == c.ID || sel != null && sel.Extra == c.ID || searching && searchCard == c.ID;
            string note = planned ? PlanText(p) : cost ? W.Ui("nDiscard") : c.Kind == CardKind.Shoot && CardEngine.Strikes(shown, x, c.Kind) ? W.Ui("nFists") : c.Kind == CardKind.Shoot && x.Ammo < 1 ? W.Ui("nEmpty")
                : c.From == CardFrom.Combo ? W.Ui("nCombo") : c.From == CardFrom.Swap ? W.Ui("nOnce") : c.From == CardFrom.Search ? W.Ui("nBack") : c.From == CardFrom.Copy ? W.Ui("nGained")
                : c.Kind == CardKind.Charge && !x.Moved ? W.Ui("nNeedsMove") : "";
            return new CardUiCard
            {
                Id = c.ID, Kind = c.Kind, Name = W.Card(c.Kind), Type = W.Query("card_type_" + c.Kind), Text = CardText(f, c.Kind), Tip = CardTip(f, c.Kind), Note = note, Command = "card:" + c.ID,
                Speed = (x.Speed + E.SpeedOf(shown, x, CardUse.Attack, c.Kind)).ToString(), Enabled = x.Able, Selected = sel != null && sel.Card == c.ID, Planned = planned, Cost = cost, Gained = c.From != CardFrom.Pile
            };
        }

        /// <summary>Short, on the card</summary>
        string CardText(CardFighter f, char k)
        {
            int all = 0;
            foreach (var h in f.Hits) all += h.Damage;
            string text = Numbers(W.Query("card_text_" + k), f, k).Replace("$all$", all.ToString());
            if (k != CardKind.Shoot) return text;
            int track = E.TrackOf(f, k, false);
            string range = f.Weapon.Near > 0 ? $"{f.Weapon.Near}-{f.Weapon.Reach}" : $"0-{f.Weapon.Reach}";
            return text.Replace("$range$", range) + "\n" + W.Ui(track < 0 ? "shotAim" : track < E.R.MoveEvasion ? "shotMovers" : "shotSure");
        }
        string CardTip(CardFighter f, char k) { return $"<b>{W.Card(k)}</b>\n{Numbers(W.Query("card_tip_" + k), f, k)}"; }
        string Numbers(string text, CardFighter f, char k)
        {
            return text.Replace("$dmg$", f.Damage.ToString()).Replace("$big$", (f.Damage * E.R.Heavy).ToString()).Replace("$speed$", CardWords.Signed(E.Lib.Card(k).Speed)).Replace("$times$", E.R.Heavy.ToString());
        }

        #endregion
    }
}
