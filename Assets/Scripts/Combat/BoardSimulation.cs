using System;
using System.Collections.Generic;
using CombatBoard;

/// <summary>
/// What the combat simulation changes about a fight of the new combat, the same as the toolbar of the web page (Tools/CombatWeb/WebFight.cs).
/// Only the fighters on the board get the equipment, skills and speed: the characters and their inventories stay as they are
/// </summary>
[Serializable]
public class BoardSimulation
{
    public const int AsField = -2;

    /// <summary>See Index_BoardCombat.fields, empty = the encounter's</summary>
    public string field = "";
    /// <summary>AsField = as defined there. Start columns count from 1. sight -1 = no limit. dark 0 or 1</summary>
    public int columns = AsField, distance = AsField, sight = AsField, dark = AsField, startA = AsField, startB = AsField;
    /// <summary>In the dark the first party member carries a lantern</summary>
    public bool lantern = true;
    /// <summary>Skill levels the party has at least</summary>
    public int firearm = 0, melee = 0;
    /// <summary>Weapon every party member carries on top, empty = none</summary>
    public string spare = "";
    /// <summary>0 = own armor, 1 = plate, 2 = plate and helmet</summary>
    public int armor = 0;
    public int speedA = 0, speedB = 0;
    public bool die = true;
    /// <summary>First round: whatever is used first is already in hand. Off = everyone holds their main weapon</summary>
    public bool freeStart = true;

    const string Lantern = "item_lantern", Helmet = "clothing_outer_head_helmet";
    static readonly string[] plate = { "clothing_outer_breastplate", "clothing_outer_gauntlet", "clothing_outer_waistplate", "clothing_outer_boots" };

    public BoardSimulation Copy() { return (BoardSimulation)MemberwiseClone(); }

    /// <summary>The field this is fought on, with the changes</summary>
    public BoardFieldDef Field(string ofEncounter)
    {
        var index = scr_System_Serializer.current.MasterList.BoardCombat;
        var f = index.GetField(field) ?? index.GetField(ofEncounter) ?? index.GetField("open") ?? new BoardFieldDef();
        int count = columns == AsField ? f.columns : columns;
        return new BoardFieldDef
        {
            ID = f.ID, columns = count, distance = distance == AsField ? f.distance : distance, sight = sight == AsField ? f.sight : sight, dark = dark == AsField ? f.dark : dark == 1,
            startA = Inside(startA, f.startA, count), startB = Inside(startB, f.startB, count), roll = f.roll, terrain = f.terrain
        };
    }
    static List<int> Inside(int chosen, List<int> defined, int columns)
    {
        if (chosen != AsField) return new List<int> { Math.Min(columns, chosen) };
        if (defined == null) return null;
        var l = new List<int>();
        foreach (int n in defined) l.Add(Math.Min(columns, Math.Max(1, n)));
        return l;
    }

    /// <summary>Before the fighters are put on the board</summary>
    public void Equip(List<BoardActor> party, List<BoardActor> enemies, bool isDark)
    {
        foreach (var a in party)
        {
            a.Speed += speedA;
            Raise(a, "firearm", firearm);
            Raise(a, "melee", melee);
            if (spare != "") Carry(a, spare);
            if (armor == 0) continue;
            for (int i = 0; i < plate.Length; i++) Wear(a, plate[i], i);
            if (armor == 2) Wear(a, Helmet, plate.Length);
        }
        foreach (var a in enemies) a.Speed += speedB;
        if (!isDark) return;
        if (!lantern || party.Count == 0 || party[0].Weapons.Exists(w => w.IsLight)) return;
        var item = Masterlist_Items.GetByID(Lantern);
        if (item == null) return;
        var light = BoardLibrary.Weapon(Lantern, item.Tags, null, false, null);
        light.IsLight = true;
        party[0].Weapons.Add(light);
    }
    static void Raise(BoardActor a, string skill, int level) { if (a.Skill(skill) < level) a.Skills[skill] = level; }

    /// <summary>Behind their own weapons, before teeth and claws. The only weapon becomes the main one</summary>
    static void Carry(BoardActor a, string id)
    {
        var item = Masterlist_Items.GetByID(id);
        ItemComponentTemplate_Weapon weapon = null;
        if (item != null) foreach (var c in item.itemComps_Template) if (c.comp_Weapon != null) weapon = c.comp_Weapon;
        if (weapon == null) return;
        a.Weapons.RemoveAll(w => w.ID == BoardSetup.BareHands);
        int place = 0;
        while (place < a.Weapons.Count && a.Weapons[place].Hands > 0 && !a.Weapons[place].IsLight) place++;
        a.Weapons.Insert(place, BoardLibrary.Weapon(id, item.Tags, weapon, false, null));
    }
    /// <summary>Over what they wear</summary>
    static void Wear(BoardActor a, string id, int place)
    {
        var item = Masterlist_Items.GetByID(id);
        if (item == null) return;
        ItemComponentTemplate_Defense defense = null;
        ItemComponentTemplate_Equippable worn = null;
        foreach (var c in item.itemComps_Template)
        {
            if (c.comp_Defense != null) defense = c.comp_Defense;
            if (c.comp_Equippable != null) worn = c.comp_Equippable;
        }
        var piece = worn == null ? null : BoardLibrary.Armor(id, defense, worn, null);
        if (piece != null) a.Worn.Insert(Math.Min(place, a.Worn.Count), piece);
    }

    /// <summary>Once they are on the board</summary>
    public void Start(BoardBattle b)
    {
        if (!die) b.Die = 0;
        if (freeStart) return;
        foreach (var a in b.Actors)
        {
            a.Hands = new List<BoardWeapon> { a.Weapons[0] };
            foreach (var w in a.Weapons) if (w.IsLight && a.Weapons[0].Hands < 2 && w != a.Weapons[0]) a.Hands.Add(w);
        }
    }
}
