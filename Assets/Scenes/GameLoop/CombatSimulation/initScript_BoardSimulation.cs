using System;
using System.Collections.Generic;
using CombatBoard;
using UnityEngine;

/// <summary>Settings of the combat simulation for the new combat. They stay as they are until the game is closed</summary>
public class initScript_BoardSimulation : MonoBehaviour
{
    public scr_HoverableText title;
    public RectTransform optionList;
    public prefab_BoardSimOption prefab_option;
    /// <summary>Weapons the party can get on top of their own</summary>
    public List<string> spareWeapons = new List<string>();

    static BoardSimulation settings = new BoardSimulation();
    const int Old = 0, Board = 1, Cards = 2;
    static int system = Board;
    static int extraEnemies = 0;
    public BoardSimulation Settings { get { return settings; } }
    public bool UseNewCombat { get { return system == Board; } }
    public bool UseCards { get { return system == Cards; } }
    /// <summary>How many more enemies than the encounter has</summary>
    public int ExtraEnemies { get { return extraEnemies; } }

    const int AsField = BoardSimulation.AsField, MostExtra = 6, MostSpeed = 9;

    class Option
    {
        public string key;
        /// <summary>Values go round: after the last comes the first</summary>
        public int[] values;
        public Func<int> get;
        public Action<int> set;
        public Func<int, string> text;
        /// <summary>Has an effect in every combat system</summary>
        public bool always = false;
        /// <summary>Also has an effect in the card combat</summary>
        public bool cards = false;
        public prefab_BoardSimOption row;

        public bool Used { get { return always || system == Board || cards && system == Cards; } }

        public void Step(int by)
        {
            int at = Array.IndexOf(values, get());
            set(values[at < 0 ? 0 : (at + by + values.Length) % values.Length]);
        }
    }
    readonly List<Option> options = new List<Option>();
    Func<string> encounterField;

    /// <summary>register: adds a button to the menu. encounterField: field of the chosen encounter</summary>
    public void Initialize(menu_combatSim menu, Action<scr_SelectableText, ButtonValidator> register, Func<string> encounterField)
    {
        this.encounterField = encounterField;
        title.SetText(Text("title"));
        Utility.DestroyAllChildrenFrom(optionList);
        options.Clear();

        var fields = scr_System_Serializer.current.MasterList.BoardCombat.fields;
        var s = settings;
        Add("system", Range(Old, Cards), () => system, n => system = n, n => Text(n == Cards ? "cards" : n == Board ? "new" : "old"), true);
        Add("extra", Range(0, MostExtra), () => extraEnemies, n => { extraEnemies = n; menu.RefreshEnemies(); }, n => "+" + n, true);
        Add("field", Range(-1, fields.Count - 1), () => fields.FindIndex(f => f.ID == s.field), n => ChooseField(n < 0 ? "" : fields[n].ID), n => n < 0 ? $"{Text("ofEncounter")}: {FieldName(Defined().ID)}" : FieldName(fields[n].ID));
        Add("columns", Range(3, 9, true), () => s.columns, n => s.columns = n, n => OfField(n, Defined().columns.ToString()));
        Add("distance", Range(1, 6, true), () => s.distance, n => s.distance = n, n => OfField(n, Defined().distance.ToString()));
        Add("sight", Range(-1, 5, true), () => s.sight, n => s.sight = n, n => n == -1 ? Text("noLimit") : OfField(n, Defined().sight < 0 ? Text("noLimit") : Defined().sight.ToString()));
        Add("startA", Range(1, 9, true), () => s.startA, n => s.startA = n, n => OfField(n, Columns(Defined().startA)));
        Add("startB", Range(1, 9, true), () => s.startB, n => s.startB = n, n => OfField(n, Columns(Defined().startB)));
        Add("dark", Range(0, 1, true), () => s.dark, n => s.dark = n, n => n == AsField ? OfField(n, YesNo(Defined().dark)) : YesNo(n == 1));
        Add("lantern", s.lantern, on => s.lantern = on, () => s.lantern);
        Add("firearm", Range(0, 3), () => s.firearm, n => s.firearm = n, n => n.ToString(), cards: true);
        Add("melee", Range(0, 3), () => s.melee, n => s.melee = n, n => n.ToString(), cards: true);
        Add("spare", Range(-1, spareWeapons.Count - 1), () => spareWeapons.IndexOf(s.spare), n => s.spare = n < 0 ? "" : spareWeapons[n], n => n < 0 ? Text("none") : ItemName(spareWeapons[n]));
        Add("armor", Range(0, 2), () => s.armor, n => s.armor = n, n => Text("armor" + n));
        Add("speedA", Range(0, MostSpeed), () => s.speedA, n => s.speedA = n, n => "+" + n);
        Add("speedB", Range(0, MostSpeed), () => s.speedB, n => s.speedB = n, n => "+" + n);
        Add("die", s.die, on => s.die = on, () => s.die);
        Add("free", s.freeStart, on => s.freeStart = on, () => s.freeStart);

        foreach (var o in options)
        {
            o.row = Instantiate(prefab_option);
            o.row.transform.SetParent(optionList, false);
            o.row.label.SetText(Text(o.key));
            string tip = Text(o.key + "Tip");
            o.row.label.SetExternalTooltip(tip);
            o.row.value.SetExternalTooltip(tip);
            register(o.row.btn_prev, new Button_Step(menu, o, -1));
            register(o.row.btn_next, new Button_Step(menu, o, 1));
        }
        Refresh();
    }
    void Add(string key, int[] values, Func<int> get, Action<int> set, Func<int, string> text, bool always = false, bool cards = false)
    {
        options.Add(new Option { key = key, values = values, get = get, set = set, text = text, always = always, cards = cards });
    }
    void Add(string key, bool now, Action<bool> set, Func<bool> get) { Add(key, Range(0, 1), () => get() ? 1 : 0, n => set(n == 1), n => YesNo(n == 1)); }

    /// <summary>Show the current values. Call after the encounter changed</summary>
    public void Refresh()
    {
        foreach (var o in options)
        {
            string value = o.text(o.get());
            o.row.value.SetText(o.Used ? value : $"<color=#ffffff60>{value}</color>");
        }
    }

    /// <summary>Another field starts with its own numbers</summary>
    void ChooseField(string id)
    {
        settings.field = id;
        settings.columns = settings.distance = settings.sight = settings.dark = settings.startA = settings.startB = AsField;
    }
    /// <summary>The chosen field without any changes</summary>
    BoardFieldDef Defined() { return new BoardSimulation { field = settings.field }.Field(encounterField()); }

    static int[] Range(int first, int last, bool asField = false)
    {
        int extra = asField ? 1 : 0;
        var r = new int[last - first + 1 + extra];
        if (asField) r[0] = AsField;
        for (int i = first; i <= last; i++) r[i - first + extra] = i;
        return r;
    }
    static string Text(string key) { return LocalizeDictionary.QueryThenParse("board_sim_" + key); }
    static string YesNo(bool on) { return Text(on ? "on" : "off"); }
    static string OfField(int n, string defined) { return n == AsField ? $"{Text("ofField")}: {defined}" : n.ToString(); }
    static string FieldName(string id) { return LocalizeDictionary.QueryThenParse("board_field_" + id); }
    static string ItemName(string id) { var item = Masterlist_Items.GetByID(id); return item != null ? item.DisplayName : id; }
    static string Columns(List<int> l) { return l == null ? "-" : string.Join(", ", l); }

    class Button_Step : ButtonValidator, I_ButtonClickable
    {
        readonly Option option;
        readonly int by;
        public Button_Step(scr_Menu parent, Option option, int by) : base(parent) { this.option = option; this.by = by; }
        public override bool IsButtonValid()
        {
            bool valid = option.Used;
            tooltip = valid ? "" : Text(option.cards ? "needsNew" : "needsBoard");
            state = valid ? ButtonValidator_States.Valid : ButtonValidator_States.Invalid;
            return valid;
        }
        public void OnClickButton() { option.Step(by); }
    }
}
