using System;
using System.Collections.Generic;
using CombatBoard;

namespace CardCombat
{
    // Everything the screen of the card combat shows, ready to draw: finished texts, tooltips and which buttons work. Filled in by CardSession.
    // A Command goes back to CardSession.Do when clicked and to CardSession.Hover when pointed at. Buttons and notes are those of the board combat.

    public class CardUiBar
    {
        public string Label = "";
        /// <summary>At the start and at the end of the step shown</summary>
        public int Value, To, Max;
    }

    public class CardUiFighter
    {
        public int Id;
        public bool Ally, Down;
        /// <summary>Ally whose cards are shown</summary>
        public bool Open;
        /// <summary>Clicking attacks them with the chosen card, or picks them as the new target</summary>
        public bool CanTarget, Retarget;
        public string Name = "", Place = "", Stats = "", StatsTip = "", Command = "";
        public List<CardUiBar> Bars = new List<CardUiBar>();
        public List<UiNote> Marks = new List<UiNote>();
        /// <summary>Allies: what is planned, On = the step shown</summary>
        public List<UiButton> Slots = new List<UiButton>();
        /// <summary>Enemies: what they do this round</summary>
        public List<UiNote> Steps = new List<UiNote>();
    }

    public class CardUiToken
    {
        public int Id;
        public string Name = "";
        /// <summary>Ghost: where somebody ends up. Alone: enemies nearby go for them first</summary>
        public bool Ally, Down, Broken, Ghost, Alone;
    }
    public class CardUiColumn
    {
        /// <summary>Command: click to move there, empty = cannot</summary>
        public string Name = "", Note = "", Command = "";
        public List<CardUiToken> Tokens = new List<CardUiToken>();
    }

    /// <summary>Attacker and target side by side</summary>
    public class CardUiCompare
    {
        public string Title = "", Left = "", Right = "", Verdict = "";
        public bool Good = false;
    }

    public class CardUiRow
    {
        /// <summary>System: nobody's action, only something that happened. Hot: belongs to what the pointer is on</summary>
        public bool Ally, System, Hot;
        public string Speed = "", Owner = "", Text = "", Result = "", ResultText = "";
        public List<string> Messages = new List<string>();
        public CardUiCompare Compare = null;
    }
    public class CardUiStep
    {
        public string Title = "", Hint = "", Command = "";
        public bool Open = false;
        public List<CardUiRow> Rows = new List<CardUiRow>();
    }

    public class CardUiCard
    {
        public int Id;
        public char Kind;
        public string Speed = "", Name = "", Type = "", Text = "", Note = "", Tip = "", Command = "";
        /// <summary>Cost: gets discarded. Gained: not one of the cards that are drawn</summary>
        public bool Enabled = true, Selected, Planned, Cost, Gained;
    }
    /// <summary>The cards of the selected ally, and what can be done with the chosen one</summary>
    public class CardUiHand
    {
        public string Name = "", Hint = "", HintKind = "", SearchHint = "", Empty = "";
        public List<UiButton> Actions = new List<UiButton>(), Search = new List<UiButton>(), Extra = new List<UiButton>();
        public List<CardUiCard> Cards = new List<CardUiCard>();
        public string ExtraTitle = "", Pile = "", PileText = "", Gains = "";
    }

    public class CardScreen
    {
        public string FieldTitle = "", FieldInfo = "", TitleAllies = "", TitleOrder = "", TitleEnemies = "";
        public List<CardUiColumn> Columns = new List<CardUiColumn>();
        public List<CardUiFighter> Allies = new List<CardUiFighter>(), Enemies = new List<CardUiFighter>();
        /// <summary>Above the steps: the outcome, or that a new target is needed</summary>
        public string Notice = "";
        /// <summary>Comparison that belongs to no row, because the attack is not possible</summary>
        public CardUiCompare Compare = null;
        /// <summary>The steps to come, then the ones already played, newest first</summary>
        public List<CardUiStep> Steps = new List<CardUiStep>();
        public CardUiHand Hand = new CardUiHand();
        /// <summary>Go is null once the fight is over, or while a new target has to be picked</summary>
        public UiButton Go = null, Auto = null, Clear = null, Undo = null, Resolve = null;
    }

    /// <summary>Texts of the card combat. Where they come from is given from outside, see Data/Combat/card_ui.json</summary>
    public class CardWords
    {
        public Func<string, string> Query = k => k;
        /// <summary>Name of a fighter by index</summary>
        public Func<int, string> ActorName = i => i.ToString();

        /// <summary>Then pairs of placeholder and value</summary>
        public string Ui(string key, params object[] values)
        {
            string text = Query("card_ui_" + key);
            for (int i = 0; i + 1 < values.Length; i += 2) text = text.Replace("$" + values[i] + "$", values[i + 1]?.ToString() ?? "");
            return text;
        }

        public string Name(int index) { return index < 0 ? "-" : ActorName(index); }
        public string Card(char kind) { return Query("card_name_" + kind); }
        public string Short(char kind) { return Query("card_short_" + kind); }
        public string Weapon(CardWeapon w) { return Query("card_weapon_" + w.ID); }
        public string Hit(string id) { return Query("card_hit_" + id); }
        public string Why(CardWhy why) { return Query("card_why_" + why); }
        public static string Signed(int n) { return n.ToString("+0;-0;0"); }

        /// <summary>A heavy swing, but an aimed shot</summary>
        public string Heavy(char kind) { return Ui(kind == CardKind.Shoot ? "aimed" : "heavy"); }
        public string Attack(char kind, bool heavy, int target) { return $"{(heavy ? Heavy(kind) : "")}{Short(kind)} → {Name(target)}"; }

        /// <summary>What somebody did, without the result</summary>
        public string Action(CardLog e)
        {
            if (e.Detail == CardDetail.ActionLost) return e.Kind == CardKind.None ? Ui("lost") : $"{Short(e.Kind)}: {Ui("lost")}";
            if (e.Detail == CardDetail.Interrupted) return Ui("interrupted");
            switch (e.Use)
            {
                case CardUse.Guard: return e.Kind == CardKind.None ? Ui("guard") : Ui("guardAgainst", "kind", Short(e.Kind));
                case CardUse.Evade: return Ui("evade");
                case CardUse.Reload: return Ui("reload");
                case CardUse.AttackWeb: return (e.Heavy ? Heavy(CardKind.None) : "") + Ui("cut");
                case CardUse.Move: return Ui("move") + (e.Value > 0 ? " →" : e.Value < 0 ? " ←" : "");
                default: return e.HitID != null ? $"{Hit(e.HitID)} → {Name(e.Target)}" : Attack(e.Kind, e.Heavy, e.Target);
            }
        }

        /// <summary>What came of it, empty = nothing to add</summary>
        public string Detail(CardLog e)
        {
            string s = "";
            switch (e.Detail)
            {
                case CardDetail.None: case CardDetail.Interrupted: return "";
                case CardDetail.ActionLost: return Why(e.Why);
                case CardDetail.Damage:
                    if (e.Hp > 0) s = Ui("hpLoss", "n", e.Hp);
                    if (e.Posture > 0) s = Join(s, Ui("postureLoss", "n", e.Posture));
                    if (s == "") s = Ui("grabbed");
                    return e.Down ? Join(s, Ui("down")) : s;
                case CardDetail.Guarded:
                    s = Query("card_detail_Guarded");
                    if (e.OwnPosture > 0) s = Join(s, Ui("nameLoss", "name", Name(e.Fighter), "n", e.OwnPosture));
                    if (e.Back > 0) s = Join(s, Ui("nameGain", "name", Name(e.Target), "n", e.Back));
                    break;
                default: s = Query("card_detail_" + e.Detail).Replace("$n$", (e.Detail == CardDetail.Clash ? e.OwnPosture : e.Value).ToString()); break;
            }
            return e.ComboLost ? $"{s} · {Ui("comboLost")}" : s;
        }
        string Join(string a, string b) { return a == "" ? b : a + Ui("comma") + b; }

        public string Note(CardLog e)
        {
            return e.Note == CardNote.BreaksOff ? Ui("breaksOff", "name", Name(e.NoteA), "other", Name(e.Target))
                : e.Note == CardNote.Exchange ? Ui("exchange", "a", Signed(e.NoteA), "b", Signed(e.NoteB)) : "";
        }

        /// <summary>Everything that is not an action</summary>
        public string Event(CardLog e)
        {
            string who = Name(e.Fighter);
            if (e.Event == CardEvent.Moved)
            {
                who = "";
                foreach (int i in e.Who) who = Join(who, Name(i));
            }
            return Query("card_event_" + e.Event).Replace("$who$", who).Replace("$other$", Name(e.Target)).Replace("$card$", e.Kind == CardKind.None ? "" : Card(e.Kind)).Replace("$n$", (e.Value + 1).ToString());
        }

        /// <summary>One line, for logs</summary>
        public string Line(CardLog e)
        {
            if (e.Event != CardEvent.Action) return Event(e);
            string d = Detail(e), n = Note(e);
            return $"{Name(e.Fighter)}: {Action(e)} [{Query("card_result_" + e.Result)}]{(d != "" ? " | " + d : "")}{(n != "" ? " | " + n : "")}";
        }
    }
}
