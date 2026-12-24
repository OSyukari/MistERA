using System;
using System.Collections.Generic;
using CombatBoard;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Fights of the new combat with living characters: what the bridge reads from them, whole fights, damage, pain, experience and saving.
/// Changes the running campaign, so it only runs in the isolated test workspace (Docs/Automation/Testing.md, command "menu BoardCombat")
/// </summary>
public static class BoardFightChecks
{
    public const string Passed = "New combat checks passed:";
    static int count;
    static readonly HashSet<Character_Trainable> fought = new HashSet<Character_Trainable>();

    static void Check(bool ok, string what)
    {
        if (!ok) throw new InvalidOperationException("New combat: " + what);
        count++;
    }

    [MenuItem("Tools/Combat/Check New Combat")]
    public static void Run()
    {
        if (!Application.isPlaying || !Application.dataPath.Contains("MistEra_workspace")) { Debug.LogWarning("New combat checks only run in play mode of the test workspace"); return; }
        count = 0;
        var party = Party();
        var failed = new List<string>(); // go on after a failure, a session takes minutes to start
        foreach (var id in new[] { "goblin_patrol_1", "goblin_patrol_2", "goblin_raid_1", "village_encounter_villager_patrol_1", "village_encounter_villager_patrol_2", "bear_encounter_2" })
            try { Fight(party, id); } catch (Exception e) { failed.Add($"{id}: {e}"); }
        try { Save(party); } catch (Exception e) { failed.Add("save: " + e); }
        foreach (var c in party) c.RestoreAll();
        foreach (var c in fought) c.RestoreAll(); // the simulation uses the same ones
        fought.Clear();
        if (failed.Count > 0) throw new InvalidOperationException("New combat, " + count + " fine, failed:\n" + string.Join("\n", failed));
        Debug.Log($"{Passed} {count}");
    }

    public const string Opened = "Combat simulation opened:", Clicked = "Combat canvas checks passed:";

    /// <summary>The way the command in the game does it, with three students beside the player. For testing the canvas</summary>
    [MenuItem("Tools/Combat/Open Combat Simulation")]
    public static void Open()
    {
        if (!Application.isPlaying || !Application.dataPath.Contains("MistEra_workspace")) { Debug.LogWarning("Only in play mode of the test workspace"); return; }
        var refs = new List<int>();
        foreach (var c in Party()) refs.Add(c.RefID);
        scr_System_CampaignManager.current.QueueCombatSimulation(scr_System_CampaignManager.current.Player, refs);
        scr_System_CampaignManager.current.FreeUpdate();
        Debug.Log($"{Opened} {refs.Count}");
    }

    /// <summary>With the canvas open: click anything that can be clicked until the fight is over</summary>
    [MenuItem("Tools/Combat/Check Combat Canvas")]
    public static void Canvas()
    {
        if (!Application.isPlaying || !Application.dataPath.Contains("MistEra_workspace")) { Debug.LogWarning("Only in play mode of the test workspace"); return; }
        var canvas = UnityEngine.Object.FindFirstObjectByType<scr_Canvas_BoardCombat>();
        Check(canvas != null, "canvas is open");
        var random = new System.Random(7);
        var watch = new System.Diagnostics.Stopwatch();
        double slowest = 0, total = 0;
        int clicks = 0, texts = 0;
        for (; clicks < 1500 && canvas.Fight.Ongoing; clicks++)
        {
            var able = new List<scr_SelectableText>();
            foreach (var t in canvas.GetComponentsInChildren<scr_SelectableText>(false))
            {
                if (t == canvas.btn_exit) continue;
                Check(t.Validator != null, "button without validator: " + t.name);
                Check(t.Text.text != "", "button without text: " + t.name);
                texts++;
                if (!t.forbidNotify && t.Validator.IsButtonValid() && t.Validator.State == ButtonValidator_States.Valid) able.Add(t);
            }
            Check(able.Count > 0, "something can be clicked");
            // mostly planning, now and then the round is played
            bool go = clicks % 40 == 39 || !canvas.btn_auto.gameObject.activeInHierarchy;
            if (!go) able.Remove(canvas.btn_go);
            var b = go ? canvas.btn_go : clicks % 40 == 38 && able.Contains(canvas.btn_auto) ? canvas.btn_auto : able[random.Next(able.Count)];
            watch.Restart();
            canvas.Notify(b.optionID);
            UnityEngine.Canvas.ForceUpdateCanvases();
            slowest = Math.Max(slowest, watch.Elapsed.TotalMilliseconds);
            total += watch.Elapsed.TotalMilliseconds;
        }
        Check(!canvas.Fight.Ongoing, "fight came to an end");
        Debug.Log($"{Clicked} {clicks} clicks, {canvas.Fight.round} rounds, {texts} buttons looked at, {total / Math.Max(1, clicks):0.0} ms on average, slowest {slowest:0} ms");
    }

    /// <summary>Three generated students, on top of what they own: sword and plate, bow and club, handgun and lantern</summary>
    static List<Character_Trainable> Party()
    {
        var l = new List<Character_Trainable>();
        var gear = new[]
        {
            new[] { "weapon_simple_cutlass", "clothing_outer_breastplate", "clothing_outer_gauntlet" },
            new[] { "weapon_simple_shortbow", "weapon_simple_club" },
            new[] { "firearm_handgun", "item_lantern" }
        };
        foreach (var baseID in new[] { "Campaign1_Char_Rin", "Campaign1_Char_Yuuka", "Campaign1_Char_Ako" })
        {
            var c = scr_System_CampaignManager.current.Combat.GetCombatDummy(baseID);
            Check(c != null, baseID);
            foreach (var id in gear[l.Count])
            {
                var item = WorldManager.Instantiate(id);
                Check(item != null, "item " + id);
                c.Inventory.AddItem(item);
                if (item.Comp_Equippable != null) c.EquipItem(item.RefID, true);
            }
            l.Add(c);
        }
        return l;
    }

    static TeamComposition[] Teams(List<Character_Trainable> party, string encounterID, out TeamTemplate encounter)
    {
        encounter = scr_System_Serializer.current.MasterList.Encounters.GetByID(encounterID);
        Check(encounter != null, "encounter " + encounterID);
        var a = new TeamComposition();
        foreach (var c in party) { c.RestoreAll(); (a.frontline.Count == 0 ? a.frontline : a.support).Add(c.RefID); }
        var b = new TeamComposition();
        foreach (var id in encounter.frontline) Add(b, b.frontline, id);
        foreach (var id in encounter.support) Add(b, b.support, id);
        return new[] { a, b };
    }
    static void Add(TeamComposition team, List<int> row, string id)
    {
        var c = scr_System_CampaignManager.current.Combat.GetCombatDummy(id, new List<int>(team.ActorRefs));
        Check(c != null, "enemy " + id);
        c.RestoreAll();
        fought.Add(c);
        row.Add(c.RefID);
        team.NotifyAddActor();
    }

    static void Fight(List<Character_Trainable> party, string encounterID)
    {
        var teams = Teams(party, encounterID, out var encounter);
        var b = BoardBridge.Create(teams[0], teams[1], encounter.field, new System.Random(1).NextDouble);
        var log = new List<string> { $"BOARD {encounterID} on [{b.Field.ID}]" };
        foreach (var a in b.Actors) log.Add(Describe(a));
        Debug.Log(string.Join("\n", log));
        Check(encounter.field == "" || b.Field.ID == encounter.field, "field");
        foreach (var a in b.Actors) Check(a.Hp >= 1 && a.Hp <= a.MaxHp && a.Weight > 1 && a.Str > 0 && a.Weapons.Count > 0 && a.Pos >= 0 && a.Pos < b.Field.Columns, "numbers of " + a.Kind);
        Check(b.Actors[0].Weapons.Exists(x => x.ID == "weapon_simple_cutlass") && b.Actors[0].Worn.Exists(x => x.Rigid && x.Parts.Contains("Torso")), "sword and plate");
        Check(b.Actors[1].Weapons.Exists(x => x.ID == "weapon_simple_shortbow" && x.Hands == 2) && b.Actors[1].Weapons.Exists(x => x.ID == "weapon_simple_club"), "bow and club");
        Check(b.Actors[2].Weapons.Exists(x => x.ID == "firearm_handgun" && x.Magazine == 4) && b.Actors[2].Weapons.Exists(x => x.IsLight) == b.Field.Dark, "handgun, lantern only in the dark");
        if (encounterID.StartsWith("goblin")) foreach (var a in b.Actors) if (a.Side == Side.B) Check(a.NightEyes, "goblins see in the dark");
        if (encounterID == "goblin_raid_1")
        {
            int riders = 0;
            foreach (var a in b.Actors) if (a.Mount >= 0) { riders++; Check(a.Elite && a.Charger && b.Actors[a.Mount].Coward && b.Actors[a.Mount].Swarm && a.Weight > 150, "rider"); }
            Check(riders == 1, "one rider");
        }
        if (encounterID == "goblin_patrol_2") Check(b.Actors[3].Elite && !b.Actors[3].Coward && !b.Actors[4].Elite && b.Actors[4].Coward && b.Actors[4].Swarm, "hobgoblin and goblin");
        if (encounterID.StartsWith("village"))
        {
            int back = 0;
            foreach (var a in b.Actors) if (a.Side == Side.B) { Check(a.Gunner && a.Moveset != null && a.Weapons.Count == 2, "villager"); if (a.Role == BoardRole.Back) back++; }
            Check(back == 1, "one villager stays back");
        }

        var before = new List<float>();
        var everyone = new List<Character_Trainable>(teams[0].Actors);
        everyone.AddRange(teams[1].Actors);
        foreach (var c in everyone) before.Add(c.Stats.HP.Value);
        float skill = 0;
        foreach (var c in party) skill += Experience(c);
        var manager = scr_System_CampaignManager.current;
        manager.StartCombat(teams[0], teams[1], "", "", "", newCombat: true, fieldID: encounter.field);
        bool hurt = false;
        for (int i = 0; i < everyone.Count; i++)
        {
            var c = everyone[i];
            Check(!manager.isInCombat(c.RefID), "fight is over");
            Check(c.Stats.HP.Value >= 0 && c.Stats.HP.Value <= before[i], "HP only goes down");
            if (c.Stats.HP.Value < before[i]) { hurt = true; Check(c.Stats.GetStatusSeverityByStringMatch("chara_status_pain_physical") > 0, "pain"); }
        }
        Check(hurt, "somebody got hurt");
        float gained = -skill;
        foreach (var c in party) gained += Experience(c);
        Check(gained > 0, "experience");
    }
    static float Experience(Character_Trainable c)
    {
        return c.Skills.GetExperience("experience_melee") + c.Skills.GetExperience("experience_firearm") + c.Skills.GetExperience("experience_projectile");
    }

    static string Describe(BoardActor a)
    {
        var weapons = new List<string>();
        foreach (var w in a.Weapons) weapons.Add(w.ID);
        var worn = new List<string>();
        foreach (var x in a.Worn) worn.Add($"{x.ID}({string.Join("/", x.Parts)})");
        var traits = new List<string>();
        if (a.Animal) traits.Add("animal"); if (a.Swarm) traits.Add("swarm"); if (a.Coward) traits.Add("coward"); if (a.Elite) traits.Add("elite"); if (a.Clever) traits.Add("clever");
        if (a.Grabber) traits.Add("grabber"); if (a.Wrestler) traits.Add("wrestler"); if (a.Gunner) traits.Add("gunner " + a.Role); if (a.NightEyes) traits.Add("night"); if (a.Charger) traits.Add("charger");
        if (a.Mount >= 0) traits.Add("rides " + a.Mount); if (a.Rider >= 0) traits.Add("ridden by " + a.Rider);
        return $"  {a.Index} {a.Side} col {a.Pos + 1} {((Character_Trainable)a.Source).CallName}: HP {a.Hp}/{a.MaxHp} STR {a.Str} {a.Weight}kg speed {a.Speed} skills {a.Skill("firearm")}/{a.Skill("projectile")}/{a.Skill("melee")} | {string.Join(", ", weapons)} | {string.Join(", ", worn)} | {string.Join(", ", traits)}";
    }

    /// <summary>A fight survives being written to and read from a save, with round and damage</summary>
    static void Save(List<Character_Trainable> party)
    {
        var teams = Teams(party, "goblin_patrol_2", out var encounter);
        var fight = new BoardFight { teamA = teams[0], teamB = teams[1], fieldID = encounter.field, victoryEventID = "", drawEventID = "", defeatEventID = "" };
        fight.Play(fight.AutoPlan());
        Check(fight.Ongoing && fight.round == 1, "one round played");
        var loaded = JsonConvert.DeserializeObject<BoardFight>(JsonConvert.SerializeObject(fight, UtilityEX.SerializerSettings), UtilityEX.SerializerSettings);
        Check(loaded.Battle.Round == 1 && loaded.Battle.Field.ID == fight.Battle.Field.ID && loaded.Battle.Actors.Length == fight.Battle.Actors.Length, "round, field and fighters after loading");
        for (int i = 0; i < fight.Battle.Actors.Length; i++) Check(loaded.Battle.Actors[i].Hp == fight.Battle.Actors[i].Hp && loaded.GetName(i) == fight.GetName(i), "HP and names after loading");
        loaded.PlayToEnd();
        Check(!loaded.Ongoing, "finished after loading");
    }
}
