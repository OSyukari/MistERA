using System.Collections.Generic;
using CombatBoard;
using UnityEngine;

/// <summary>
/// Turns the game's definitions into the rules of the new combat (Assets/Scripts/Combat/Board). Built once per loaded MasterList.<br/>
/// Tools/CombatWeb/GameData.cs does the same from the json files: a new property has to be read in both
/// </summary>
public static class BoardLibrary
{
    static MasterList source = null;
    static BoardRules rules = null;

    public static BoardRules Rules
    {
        get
        {
            var master = scr_System_Serializer.current.MasterList;
            if (rules == null || source != master) { rules = Build(master); source = master; }
            return rules;
        }
    }

    public static BoardRules Build(MasterList master)
    {
        var defs = master.BoardCombat;
        var r = new BoardRulesBuilder(defs.rules, e => Debug.LogError("BoardLibrary: " + e));
        var all = new List<CombatAction>(master.CombatActions.list);
        all.AddRange(defs.actions);
        foreach (var a in all) if (a.board == null || !a.board.exclude) r.AddAction(Action(a));
        foreach (var a in all) if (a.Reaction.isValid) r.AddCounter(a.ID, a.Reaction.CounterMoves[0], a.Reaction.TriggerConditions.MaxRange, a.Reaction.TriggerConditions.MaxEvasion);
        foreach (var p in master.CombatActionPresets.list) if (!p.forbidUseInRandom) r.AddPreset(p.ID, p.ActionIDs, p.favourite);
        foreach (var s in defs.sets) r.AddSet(s);
        foreach (var x in defs.executions) r.AddExecution(x);
        return r.Done();
    }

    static BoardAction Action(CombatAction a)
    {
        var x = new BoardAction
        {
            ID = a.ID, Tags = a.tags, RequireTags = a.itemRequirement.requireTags,
            Movement = a.Movement, Evasion = a.Evasion, PostureMod = a.PostureMod, SpeedMod = a.speedMod, HideInSelect = a.HideInSelect
        };
        if (a is CombatAction_Attack atk)
        {
            x.IsAttack = true;
            x.Tracking = BoardSetup.Exact(atk.tracking);
            x.Strength = atk.strength;
            x.Range = atk.range;
            x.MoveType = atk.moveType.ToString();
        }
        foreach (var stat in a.extraMods.mods) foreach (var m in stat.Value) x.Mods.Add(new BoardMod { Stat = stat.Key, RequireTags = m.requireTags, Value = BoardSetup.Exact(m.Value) });
        a.board?.Apply(x);
        return x;
    }

    public static BoardWeapon Weapon(string id, List<string> tags, ItemComponentTemplate_Weapon w, bool partOfBody, object item)
    {
        var x = new BoardWeapon { ID = id, Tags = tags, Source = item, Hands = partOfBody ? 0 : 1 };
        if (w == null) return x;
        x.Balance = w.Balance;
        if (!partOfBody) x.Hands = w.hands;
        x.Magazine = w.magazine;
        x.ShotRange = w.shotRange;
        x.Closest = w.closest;
        x.Skill = w.skill;
        x.SkillLevel = w.skillLevel;
        x.SkillPenalty = BoardSetup.Exact(w.skillPenalty);
        foreach (var d in w.DamageTypes)
        {
            var types = d.Value.targetDamageTypes;
            x.Damage[d.Key.ToString()] = new BoardDamage { Ratio = BoardSetup.Exact(d.Value.convertRatio), Type = types.Count > 0 ? types[0].ToString() : "" };
        }
        return x;
    }

    /// <summary>null if it does not protect anything</summary>
    public static BoardArmor Armor(string id, ItemComponentTemplate_Defense d, ItemComponentTemplate_Equippable worn, object item)
    {
        if (d == null || d.armorLayers.Count == 0) return null;
        var x = new BoardArmor { ID = id, Source = item, Rigid = d.rigid, Integrity = d.isBreakable ? d.integrity : double.MaxValue };
        foreach (var layer in d.armorLayers) foreach (var type in layer.applyToDamageTypes)
        {
            x.Layers.TryGetValue(type.ToString(), out var had);
            x.Layers[type.ToString()] = had + layer.damageReductionValue;
        }
        if (d.protects != null) AddParts(x.Parts, d.protects);
        else { AddParts(x.Parts, worn.equipSlot); AddParts(x.Parts, worn.coverSlot); }
        return x.Parts.Count > 0 ? x : null;
    }
    static void AddParts(List<string> parts, List<BodyPartEquipSlot> slots)
    {
        foreach (var slot in slots)
        {
            string part = BoardSetup.PartOf(slot.ToString());
            if (part != null && !parts.Contains(part)) parts.Add(part);
        }
    }
}
