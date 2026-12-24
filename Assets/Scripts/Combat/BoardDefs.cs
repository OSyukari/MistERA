using System.Collections.Generic;
using CombatBoard;
using UnityEngine;

// Definitions of the new combat (Docs/Combat/Plan_UnityPort.md), loaded from "BoardCombat" in def files, see Data/Combat/board_*.json.
// Kept apart from CombatActions so today's combat never offers them. Definitions that need nothing from the game are in Board/BoardSetup.cs

[System.Serializable]
public class Index_BoardCombat : I_IndexHasID, I_IndexMergeable
{
    /// <summary>Actions only the new combat has</summary>
    public List<CombatAction> actions = new List<CombatAction>();
    public List<BoardSetDef> sets = new List<BoardSetDef>();
    public List<BoardExecutionDef> executions = new List<BoardExecutionDef>();
    public List<BoardTerrain> terrain = new List<BoardTerrain>();
    public List<BoardFieldDef> fields = new List<BoardFieldDef>();
    public List<BoardFighterDef> fighters = new List<BoardFighterDef>();
    /// <summary>Numbers, body parts and gaps. The last file that has it wins</summary>
    public BoardRules rules = null;

    public void MergeWith(I_IndexMergeable list)
    {
        var l = list as Index_BoardCombat;
        if (l == null) return;
        actions.AddRange(l.actions);
        sets.AddRange(l.sets);
        executions.AddRange(l.executions);
        terrain.AddRange(l.terrain);
        fields.AddRange(l.fields);
        fighters.AddRange(l.fighters);
        if (l.rules != null) rules = l.rules;
    }

    readonly Dictionary<string, BoardTerrain> terrainByID = new Dictionary<string, BoardTerrain>();
    readonly Dictionary<string, BoardFieldDef> fieldByID = new Dictionary<string, BoardFieldDef>();
    public BoardTerrain GetTerrain(string id)
    {
        if (terrainByID.TryGetValue(id, out var t)) return t;
        Debug.LogError($"unknown board terrain [{id}]");
        return null;
    }
    public BoardFieldDef GetField(string id) { return id != null && fieldByID.TryGetValue(id, out var f) ? f : null; }

    public void RegisterAllID(List<string> s)
    {
        s.Add($"Index_BoardCombat : {actions.Count} actions, {sets.Count} sets, {fields.Count} fields, {fighters.Count} fighters");
        foreach (var t in terrain) if (!terrainByID.TryAdd(t.ID, t)) Debug.LogError($"duplicate board terrain ID {t.ID}");
        foreach (var f in fields) if (!fieldByID.TryAdd(f.ID, f)) Debug.LogError($"duplicate board field ID {f.ID}");
        foreach (var a in actions) if ((a.Movement != 0 || a.Evasion != 0) && !a.tags.Contains("movement")) a.tags.Add("movement"); // as Index_CombatActions does
    }
}
