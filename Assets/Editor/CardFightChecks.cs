using System;
using System.Collections.Generic;
using CardCombat;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Fights of the card combat with living characters: definitions, new creatures, what the bridge reads from them, whole fights, damage and pain.
/// Changes the running campaign, so it only runs in the isolated test workspace (Docs/Automation/Testing.md, command "menu CardCombat")
/// </summary>
public static class CardFightChecks
{
    public const string Passed = "Card combat checks passed:";
    static int count;
    static readonly HashSet<Character_Trainable> fought = new HashSet<Character_Trainable>();

    static void Check(bool ok, string what)
    {
        if (!ok) throw new InvalidOperationException("Card combat: " + what);
        count++;
    }

    static readonly string[] encounters =
    {
        "goblin_patrol_1", "goblin_patrol_2", "goblin_raid_1", "bear_encounter_2", "village_encounter_villager_patrol_1",
        "skeletons_1", "skeletons_2", "skeletons_3", "zombies_1", "zombies_2", "undead_1", "spiders_1", "spiders_2", "spiders_goblins_1"
    };

    [MenuItem("Tools/Combat/Check Card Combat")]
    public static void Run()
    {
        if (!Application.isPlaying || !Application.dataPath.Contains("MistEra_workspace")) { Debug.LogWarning("Card combat checks only run in play mode of the test workspace"); return; }
        count = 0;
        var party = Party();
        var failed = new List<string>(); // go on after a failure, a session takes minutes to start
        var log = new List<string> { "CARDS fights" };
        foreach (var id in encounters)
            try { log.Add(Fight(party, id)); } catch (Exception e) { failed.Add($"{id}: {e}"); }
        Debug.Log(string.Join("\n", log));
        try { log.Clear(); log.Add("CARDS ranged weapons"); Ranged(party[2], log); Debug.Log(string.Join("\n", log)); } catch (Exception e) { failed.Add("ranged: " + e); }
        foreach (var id in new[] { "goblin_patrol_1", "skeletons_2", "zombies_1", "spiders_1" })
            try { PlayedByItself(party, id); } catch (Exception e) { failed.Add($"{id} by itself: {e}"); }
        try { Save(party); } catch (Exception e) { failed.Add("save: " + e); }
        foreach (var c in party) c.RestoreAll();
        foreach (var c in fought) c.RestoreAll();
        fought.Clear();
        if (failed.Count > 0) throw new InvalidOperationException("Card combat, " + count + " fine, failed:\n" + string.Join("\n", failed));
        Debug.Log($"{Passed} {count}");
    }

    /// <summary>Three generated students, on top of what they own: sword and plate, club, handgun</summary>
    static List<Character_Trainable> Party()
    {
        var l = new List<Character_Trainable>();
        var gear = new[]
        {
            new[] { "weapon_simple_cutlass", "clothing_outer_breastplate" },
            new[] { "weapon_simple_club" },
            new[] { "firearm_handgun" }
        };
        foreach (var baseID in new[] { "Campaign1_Char_Rin", "Campaign1_Char_Yuuka", "Campaign1_Char_Ako" })
        {
            var c = scr_System_CampaignManager.current.Combat.GetCombatDummy(baseID);
            Check(c != null, baseID);
            var own = new List<Item_Instance>();
            foreach (var x in c.Inventory.Contents) if (x != null && x.Comp_Weapon != null) own.Add(x);
            foreach (var x in own) c.Inventory.Remove(x);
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

    static void Add(TeamComposition team, List<int> row, string id)
    {
        var c = scr_System_CampaignManager.current.Combat.GetCombatDummy(id, new List<int>(team.ActorRefs));
        Check(c != null, "enemy " + id);
        c.RestoreAll();
        fought.Add(c);
        row.Add(c.RefID);
        team.NotifyAddActor();
    }

    static string Fight(List<Character_Trainable> party, string encounterID)
    {
        var encounter = scr_System_Serializer.current.MasterList.Encounters.GetByID(encounterID);
        Check(encounter != null, "encounter " + encounterID);
        var a = new TeamComposition();
        foreach (var c in party) { c.RestoreAll(); a.frontline.Add(c.RefID); }
        var b = new TeamComposition();
        foreach (var id in encounter.frontline) Add(b, b.frontline, id);
        foreach (var id in encounter.support) Add(b, b.support, id);

        var random = new System.Random(encounterID.Length);
        var battle = CardBridge.Create(a, b, random.NextDouble);
        var text = new List<string>();
        foreach (var f in battle.Fighters)
        {
            var c = (Character_Trainable)f.Source;
            text.Add($"    {c.CallName} [{(f.Side == 0 ? f.Weapon.ID : f.Foe.ID)}] HP {f.Hp}/{f.MaxHp} posture {f.MaxPosture} armor {f.Armor} {f.Weight}kg speed {f.BaseSpeed} skill {f.Skill} column {f.Pos + 1}{(f.Set != null ? " | " + f.Set.Steps : "")}");
            Check(f.Hp >= 1 && f.Hp <= f.MaxHp && f.MaxPosture > 0 && f.Weight > 1 && f.Damage > 0, "numbers of " + c.CallName);
        }
        Check(battle.Fighters.Length == party.Count + encounter.frontline.Count + encounter.support.Count, "everybody takes part");
        Check(battle.Fighters[0].Weapon.ID == "cutlass" && battle.Fighters[0].Armor == 2, "sword and plate");
        // body + breastplate 8 + cutlass 1.2, and what else she owns and wears; nothing but the weapon counts for the others unless it has a weight
        var plated = (Character_Trainable)battle.Fighters[0].Source;
        Check(battle.Fighters[0].Weight >= plated.Body.Weight + 9 && battle.Fighters[0].Weight < plated.Body.Weight + 25, "weight with plate: " + battle.Fighters[0].Weight + " of " + plated.Body.Weight);
        Check(battle.Fighters[1].Weapon.ID == "club" && battle.Fighters[2].Weapon.ID == "handgun" && battle.Fighters[2].Ammo == 4, "club and handgun");
        foreach (var f in battle.Fighters) if (f.Side == 1) Check(Expected(encounterID, f), $"{encounterID}: {f.Foe.ID} for {((Character_Trainable)f.Source).Race.ID}");

        var planner = new CardPlanner(CardBridge.Engine);
        int steps = 0;
        while (battle.Result == CardResult.Ongoing && battle.Round <= 40 && steps < 400)
        {
            planner.AutoSearch(battle);
            planner.Auto(battle, true);
            if (CardEngine.Done(battle)) { CardBridge.Engine.EndRound(battle); continue; }
            CardBridge.Engine.Resolve(battle);
            while (battle.Retarget != null) CardBridge.Engine.Retarget(battle, battle.Retarget.Choices[0]);
            CardBridge.ApplyDamage(battle);
            steps++;
        }
        Check(battle.Result != CardResult.Ongoing, encounterID + " comes to an end");
        foreach (var f in battle.Fighters)
        {
            var stats = ((Character_Trainable)f.Source).Stats;
            Check((int)Math.Round(stats.HP.Value) == f.Hp, $"HP handed back: {stats.HP.Value} and {f.Hp}");
            if (f.Hp < f.MaxHp) Check(stats.GetStatusSeverityByStringMatch("chara_status_pain_physical") > 0, "pain");
        }
        return $"  {encounterID}: {battle.Result} in {battle.Round} rounds, {steps} steps\n{string.Join("\n", text)}";
    }

    static TeamComposition[] Teams(List<Character_Trainable> party, string encounterID)
    {
        var encounter = scr_System_Serializer.current.MasterList.Encounters.GetByID(encounterID);
        var a = new TeamComposition();
        foreach (var c in party) { c.RestoreAll(); a.frontline.Add(c.RefID); }
        var b = new TeamComposition();
        foreach (var id in encounter.frontline) Add(b, b.frontline, id);
        foreach (var id in encounter.support) Add(b, b.support, id);
        return new[] { a, b };
    }
    static float Experience(List<Character_Trainable> party)
    {
        float n = 0;
        foreach (var c in party) n += c.Skills.GetExperience("experience_melee") + c.Skills.GetExperience("experience_firearm") + c.Skills.GetExperience("experience_projectile");
        return n;
    }

    /// <summary>The way the game starts it: without the player it plays itself to the end</summary>
    static void PlayedByItself(List<Character_Trainable> party, string encounterID)
    {
        var teams = Teams(party, encounterID);
        var everyone = new List<Character_Trainable>(teams[0].Actors);
        everyone.AddRange(teams[1].Actors);
        float before = Experience(party);
        var manager = scr_System_CampaignManager.current;
        manager.Combat.StartCombat(teams[0], teams[1], "", "", "", cardCombat: true);
        bool hurt = false;
        foreach (var c in everyone)
        {
            Check(!manager.isInCombat(c.RefID), "fight is over");
            Check(c.Stats.HP.Value >= 0, "HP");
            if (c.Stats.HP.Value < c.Stats.HP.MaxValue) hurt = true;
        }
        Check(hurt, "somebody got hurt");
        Check(Experience(party) > before, "experience");
    }

    /// <summary>A fight survives being written to and read from a save, with round and damage</summary>
    static void Save(List<Character_Trainable> party)
    {
        var teams = Teams(party, "zombies_1");
        var fight = new CardFight { teamA = teams[0], teamB = teams[1], forcePlayerInstance = true, simulation = new BoardSimulation { melee = 2 } };
        Check(fight.Battle.Fighters[0].Skill == 1, "trained by the settings of the simulation");
        for (int i = 0; i < 60 && fight.round < 3 && fight.Ongoing; i++) { fight.Session.Do("auto"); fight.Session.Do("go"); while (fight.Battle.Retarget != null) fight.Session.Do("foe:" + fight.Battle.Retarget.Choices[0]); }
        Check(fight.Ongoing && fight.round == 3, "third round, is " + fight.round);
        var loaded = JsonConvert.DeserializeObject<CardFight>(JsonConvert.SerializeObject(fight, UtilityEX.SerializerSettings), UtilityEX.SerializerSettings);
        Check(loaded.Battle.Round == 3 && loaded.simulation != null && loaded.canLeave, "round and settings after loading");
        int up = 0;
        foreach (var f in fight.Battle.Fighters) if (f.Hp > 0) up++;
        Check(loaded.Battle.Fighters.Length == up, "whoever still stands goes on after loading");
        foreach (var f in loaded.Battle.Fighters)
        {
            bool found = false;
            foreach (var x in fight.Battle.Fighters) if (x.Source == f.Source) found = x.Hp == f.Hp;
            Check(found, "HP after loading");
        }
    }

    public const string Clicked = "Card canvas checks passed:";

    /// <summary>With the canvas open: click anything that can be clicked until the fight is over</summary>
    [MenuItem("Tools/Combat/Check Card Canvas")]
    public static void Canvas()
    {
        if (!Application.isPlaying || !Application.dataPath.Contains("MistEra_workspace")) { Debug.LogWarning("Only in play mode of the test workspace"); return; }
        var canvas = UnityEngine.Object.FindFirstObjectByType<scr_Canvas_CardCombat>();
        Check(canvas != null, "canvas is open");
        var random = new System.Random(7);
        var watch = new System.Diagnostics.Stopwatch();
        double slowest = 0, total = 0;
        int clicks = 0, texts = 0, cards = 0;
        for (; clicks < 1500 && canvas.Fight.Ongoing; clicks++)
        {
            var able = new List<scr_SelectableText>();
            foreach (var t in canvas.GetComponentsInChildren<scr_SelectableText>(false))
            {
                Check(t.Validator != null, "button without validator: " + t.name);
                Check(t.Text.text != "", "button without text: " + t.name);
                texts++;
                if (t != canvas.btn_exit && t != canvas.btn_go && !t.forbidNotify && t.Validator.IsButtonValid()) able.Add(t);
            }
            var view = canvas.Fight.Session.View();
            int shown = 0;
            foreach (var c in canvas.GetComponentsInChildren<prefab_Card>(false)) { shown++; cards++; Check(c.art.sprite != null, "picture of a card"); }
            Check(shown == view.Hand.Cards.Count, "cards on screen");
            var boxes = new List<string>(); // whatever is no button
            foreach (var c in view.Hand.Cards) if (c.Enabled) boxes.Add(c.Command);
            foreach (var c in view.Columns) if (c.Command != "") { boxes.Add(c.Command); boxes.Add(c.Command); }
            foreach (var f in view.Enemies) if (f.CanTarget) for (int i = 0; i < 4; i++) boxes.Add(f.Command);
            foreach (var f in view.Allies) boxes.Add(f.Command);

            watch.Restart();
            if (canvas.Fight.Battle.Retarget != null) canvas.Do("foe:" + canvas.Fight.Battle.Retarget.Choices[0]);
            else if (clicks % 40 == 38) canvas.Notify(canvas.btn_auto.optionID);
            else if (clicks % 40 == 39 || able.Count + boxes.Count == 0) canvas.Notify(canvas.btn_go.optionID);
            else
            {
                int n = random.Next(able.Count + boxes.Count);
                if (n < able.Count) canvas.Notify(able[n].optionID); else canvas.Do(boxes[n - able.Count]);
            }
            UnityEngine.Canvas.ForceUpdateCanvases();
            slowest = Math.Max(slowest, watch.Elapsed.TotalMilliseconds);
            total += watch.Elapsed.TotalMilliseconds;
        }
        Check(!canvas.Fight.Ongoing, "fight came to an end");
        Debug.Log($"{Clicked} {clicks} clicks, {canvas.Fight.Result} in {canvas.Fight.round} rounds, {texts} buttons and {cards} cards looked at, {total / Math.Max(1, clicks):0.0} ms on average, slowest {slowest:0} ms");
    }

    /// <summary>Every ranged weapon gets its own deck and speed</summary>
    static void Ranged(Character_Trainable c, List<string> log)
    {
        var expected = new Dictionary<string, string>
        {
            { "firearm_handgun", "handgun" }, { "firearm_rifle", "rifle" }, { "weapon_simple_shortbow", "bow" }, { "weapon_simple_lightcrossbow", "crossbow" }, { "weapon_simple_sling", "sling" }
        };
        foreach (var x in expected)
        {
            var own = new List<Item_Instance>();
            foreach (var i in c.Inventory.Contents) if (i != null && i.Comp_Weapon != null) own.Add(i);
            foreach (var i in own) c.Inventory.Remove(i);
            c.Inventory.AddItem(WorldManager.Instantiate(x.Key));
            c.RestoreAll();
            var a = new TeamComposition();
            a.frontline.Add(c.RefID);
            var b = new TeamComposition();
            Add(b, b.frontline, "creature_goblin_club");
            var w = CardBridge.Create(a, b, new System.Random(1).NextDouble).Fighters[0];
            log.Add($"  {x.Key}: {w.Weapon.ID}, speed {w.Weapon.Speed}, tracking {w.Weapon.Track}, {w.Weight}kg");
            Check(w.Weapon.ID == x.Value && w.Weapon.Gun, x.Key + " uses " + w.Weapon.ID);
            Check(w.Weapon.Speed > 2 == x.Key.StartsWith("firearm"), "only bullets are faster than a thrust");
        }
    }

    static bool Expected(string encounter, CardFighter f)
    {
        string id = f.Foe.ID;
        if (encounter.StartsWith("goblin")) return id == "goblin" || id == "hobgoblin" || id == "boar";
        if (encounter.StartsWith("bear")) return id == "bear";
        if (encounter.StartsWith("village")) return id == "person" || id == "animal";
        if (encounter.StartsWith("skeletons")) return id.StartsWith("skeleton") && f.Weight <= 60 && (id == "skeleton_warrior") == (f.Armor == 2);
        if (encounter.StartsWith("zombies")) return id == "zombie" && f.Weight >= 50 && f.Armor == 0;
        if (encounter.StartsWith("undead")) return id == "zombie" || id == "skeleton";
        return id == "spider" ? f.Pos == 2 : encounter == "spiders_goblins_1" && id == "goblin";
    }
}
