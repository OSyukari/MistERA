using System;
using System.Collections.Generic;
using CardCombat;
using UnityEngine;

/// <summary>Turns the game's characters into fighters of the card combat and hands damage back to them</summary>
public static class CardBridge
{
    static Index_CardCombat source = null;
    static CardEngine engine = null;

    /// <summary>Built once per loaded MasterList</summary>
    public static CardEngine Engine
    {
        get
        {
            var index = scr_System_Serializer.current.MasterList.CardCombat;
            if (engine == null || source != index) { engine = new CardEngine(index.GetLibrary()); source = index; }
            return engine;
        }
    }

    /// <summary>teamA plays with cards, teamB with sets. Whoever has no HP left does not take part</summary>
    public static CardBattle Create(TeamComposition teamA, TeamComposition teamB, Func<double> random, BoardSimulation simulation = null)
    {
        var party = new List<CardPerson>();
        var foes = new List<CardFoe>();
        var who = new List<Character_Trainable>();
        foreach (var c in teamA.Actors) if (Hp(c) > 0) { party.Add(Person(c, simulation)); who.Add(c); }
        foreach (var c in teamB.Actors)
        {
            if (Hp(c) <= 0) continue;
            var foe = Foe(c);
            if (foe != null) { foes.Add(foe); who.Add(c); }
        }
        var b = Engine.Create(party, foes, random);
        for (int i = 0; i < who.Count; i++)
        {
            var f = b.Fighters[i];
            f.Source = who[i];
            f.Hp = f.SyncedHp = Math.Min(f.MaxHp, Hp(who[i]));
        }
        return b;
    }

    static int Hp(Character_Trainable c) { return (int)c.Stats.HP.Value; }

    static void Body(CardBody x, Character_Trainable c, double posturePerHp)
    {
        x.Hp = Math.Max(1, (int)c.Stats.HP.MaxValue);
        x.Posture = Math.Max(1, (int)Math.Floor(x.Hp * posturePerHp + 0.5));
        x.Armor = Math.Max(x.Armor, Armor(c));
        // body, everything worn and the weapon in hand, see Item_Base.weight
        double weight = c.Body.Weight;
        foreach (var item in scr_System_CampaignManager.current.GetAllEquippedItemsFrom(c)) if (item.Base != null) weight += item.Base.weight;
        Weapon(c, out var wielded);
        if (wielded != null && wielded.Base != null) weight += wielded.Base.weight;
        x.Weight = Math.Max(1, (int)Math.Round(weight));
    }

    /// <summary>simulation: skill levels the party has at least</summary>
    static CardPerson Person(Character_Trainable c, BoardSimulation simulation)
    {
        var r = Engine.R;
        var x = new CardPerson { ID = c.Race.ID };
        Body(x, c, r.PartyPosture);
        x.Speed = r.PartySpeed - (x.Armor >= r.HeavyArmor ? r.HeavyArmorSpeed : 0);
        var w = Weapon(c, out _);
        x.Weapon = w.ID;
        int level = c.GetSkillLevel(w.Skill);
        if (simulation != null) level = Math.Max(level, w.Skill == "skill_firearm" ? simulation.firearm : w.Skill == "skill_melee" ? simulation.melee : 0);
        x.Skill = level >= r.ExpertFrom ? 2 : level >= r.TrainedFrom ? 1 : 0;
        return x;
    }

    /// <summary>The first carried weapon there is a deck for, in inventory order. wielded: null for bare hands</summary>
    static CardWeapon Weapon(Character_Trainable c, out Item_Instance wielded)
    {
        var all = Engine.Lib.Weapons;
        foreach (var item in c.Inventory.Contents)
        {
            if (item == null || item.markForDelete || item.Count < 1 || item.Comp_Weapon == null) continue;
            wielded = item;
            foreach (var w in all) if (w.RequireTags.Count > 0 && HasAll(item.ItemTags, w.RequireTags)) return w;
        }
        wielded = null;
        foreach (var w in all) if (w.RequireTags.Count == 0) return w;
        Debug.LogError("CardBridge: no deck for bare hands");
        return all[0];
    }

    static bool HasAll(List<string> tags, List<string> require)
    {
        foreach (var t in require) if (!tags.Contains(t)) return false;
        return true;
    }

    static CardFoe Foe(Character_Trainable c)
    {
        var tags = c.ActorKeywords;
        foreach (var def in Engine.Lib.Foes)
        {
            if (!def.Matches(tags)) continue;
            var x = def.Clone();
            Body(x, c, def.PosturePerHp);
            return x;
        }
        Debug.LogError($"CardBridge: nothing in the foes of CardCombat fits [{c.Race.ID}]");
        return null;
    }

    /// <summary>Outer clothing on the torso: rigid armor counts as heavy, anything else that protects as light</summary>
    static int Armor(Character_Trainable c)
    {
        var r = Engine.R;
        int armor = 0;
        foreach (var item in scr_System_CampaignManager.current.GetAllEquippedItemsFrom(c))
        {
            if (item.Comp_Equippable == null || item.Comp_Defense == null) continue;
            var worn = item.Comp_Equippable.CompTemplate.comp_Equippable;
            var d = item.Comp_Defense.CompTemplate.comp_Defense;
            if (d.armorLayers.Count == 0 || worn.equipLayer != BodyEquipLayer.Outer || !worn.equipSlot.Contains(BodyPartEquipSlot.Torso)) continue; // a shirt is no armor
            armor = Math.Max(armor, d.rigid ? r.HeavyArmor : r.LightArmor);
        }
        return armor;
    }

    /// <summary>Give the damage of a played step to the characters, with the pain that comes with it. Call after every real step</summary>
    public static void ApplyDamage(CardBattle b)
    {
        foreach (var f in b.Fighters)
        {
            int change = f.Hp - f.SyncedHp;
            if (change == 0) continue;
            f.SyncedHp = f.Hp;
            var stats = ((Character_Trainable)f.Source).Stats;
            stats.HP.ApplyAndGetDelta((float)change);
            if (change < 0) stats.AddOrModStatus("chara_status_pain_physical", -change);
        }
    }
}
