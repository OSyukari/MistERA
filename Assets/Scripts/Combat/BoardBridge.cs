using System;
using System.Collections.Generic;
using CombatBoard;
using UnityEngine;

/// <summary>Puts the game's characters on the board of the new combat and hands damage back to them</summary>
public static class BoardBridge
{
    public const string LightTag = "combat_light";
    const string DefaultField = "open";
    static readonly string[] combatSkills = { "firearm", "projectile", "melee" };

    /// <summary>fieldID: see Index_BoardCombat.fields, unknown or empty = open ground</summary>
    public static BoardBattle Create(TeamComposition teamA, TeamComposition teamB, string fieldID, Func<double> random)
    {
        var index = scr_System_Serializer.current.MasterList.BoardCombat;
        var def = index.GetField(fieldID);
        if (def == null)
        {
            if (!string.IsNullOrEmpty(fieldID)) Debug.LogError($"BoardBridge: unknown field [{fieldID}]");
            def = index.GetField(DefaultField) ?? new BoardFieldDef();
        }
        return Create(teamA, teamB, def, random);
    }
    /// <summary>simulation: changes to the fighters, null for a real fight</summary>
    public static BoardBattle Create(TeamComposition teamA, TeamComposition teamB, BoardFieldDef def, Func<double> random, BoardSimulation simulation = null)
    {
        var index = scr_System_Serializer.current.MasterList.BoardCombat;
        List<BoardActor> a = Fighters(teamA, def.dark), b = Fighters(teamB, def.dark);
        simulation?.Equip(a, b, def.dark);
        var battle = BoardSetup.Battle(BoardSetup.Field(def, index.GetTerrain, random), def, a, teamA.frontline.Count, b, teamB.frontline.Count, BoardLibrary.Rules.SpeedDie);
        simulation?.Start(battle);
        return battle;
    }
    static List<BoardActor> Fighters(TeamComposition team, bool dark)
    {
        var l = new List<BoardActor>();
        foreach (var c in team.Actors) l.Add(Fighter(c, dark));
        return l;
    }

    /* ---------- one character ---------- */

    static BoardActor Fighter(Character_Trainable c, bool dark)
    {
        var a = new BoardActor
        {
            Source = c, Kind = c.Race.ID,
            Str = (int)c.Stats.Strength.FinalValue(), Weight = Math.Max(1, c.Body.Weight),
            MaxHp = (int)c.Stats.HP.MaxValue, Hp = (int)c.Stats.HP.Value
        };
        a.SyncedHp = a.Posture = a.Hp;
        AddWeapons(a, c, dark);
        AddArmor(a, c);
        foreach (var id in combatSkills) a.Skills[id] = c.GetSkillLevel("skill_" + id);
        foreach (var def in scr_System_Serializer.current.MasterList.BoardCombat.fighters) if (def.Matches(c.ActorKeywords, a.Weapons)) def.Apply(a);
        return a;
    }

    /// <summary>Carried weapons in inventory order, then teeth and claws, then a light if the field needs one. The first is the main weapon</summary>
    static void AddWeapons(BoardActor a, Character_Trainable c, bool dark)
    {
        BoardWeapon light = null;
        foreach (var item in c.Inventory.Contents)
        {
            if (item == null || item.markForDelete || item.Count < 1) continue;
            if (item.Comp_Weapon != null) a.Weapons.Add(BoardLibrary.Weapon(item.BaseID, item.ItemTags, item.Comp_Weapon.Comp, false, item));
            else if (dark && light == null && item.ItemTags.Contains(LightTag)) light = BoardLibrary.Weapon(item.BaseID, item.ItemTags, null, false, item);
        }
        var known = new HashSet<string>();
        foreach (var part in c.Body.Body)
        {
            if (part.Comp_Weapon == null || !known.Add(part.Base.ID)) continue; // four paws are one weapon
            a.Weapons.Add(BoardLibrary.Weapon(part.Base.ID, part.ItemTags, part.Comp_Weapon.Comp, true, part));
        }
        if (a.Weapons.Count == 0) a.Weapons.Add(new BoardWeapon { ID = BoardSetup.BareHands, Hands = 0 });
        if (light != null) { light.IsLight = true; a.Weapons.Add(light); }
    }

    /// <summary>What is worn, outermost first</summary>
    static void AddArmor(BoardActor a, Character_Trainable c)
    {
        var worn = scr_System_CampaignManager.current.GetAllEquippedItemsFrom(c);
        for (var layer = BodyEquipLayer.Outer; layer > BodyEquipLayer.None; layer--) foreach (var item in worn)
        {
            if (item.Comp_Equippable == null || item.Comp_Defense == null) continue;
            var equip = item.Comp_Equippable.CompTemplate.comp_Equippable;
            if (equip.equipLayer != layer) continue;
            var armor = BoardLibrary.Armor(item.BaseID, item.Comp_Defense.CompTemplate.comp_Defense, equip, item);
            if (armor != null) a.Worn.Add(armor);
        }
    }

    /* ---------- back to the game ---------- */

    /// <summary>Give the damage of a played round to the characters, with the pain that comes with it. Call after every real Simulate</summary>
    public static void ApplyDamage(BoardBattle b)
    {
        foreach (var a in b.Actors)
        {
            int change = a.Hp - a.SyncedHp;
            if (change == 0) continue;
            a.SyncedHp = a.Hp;
            var stats = ((Character_Trainable)a.Source).Stats;
            stats.HP.ApplyAndGetDelta((float)change);
            if (change < 0) stats.AddOrModStatus("chara_status_pain_physical", -change);
        }
    }
}
