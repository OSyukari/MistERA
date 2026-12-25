using System;
using System.Collections.Generic;
using CombatBoard;
using Newtonsoft.Json;
using UnityEngine;

/// <summary>
/// One running fight of the new combat, the counterpart of CombatInstance. Held by CombatManager and saved with it: a fight loaded from a save
/// goes on in the same round with the characters' current HP, everyone back at their start column.
/// </summary>
public class BoardFight
{
    public TeamComposition teamA = new TeamComposition(), teamB = new TeamComposition();
    /// <summary>See Index_BoardCombat.fields</summary>
    public string fieldID = "";
    public string victoryEventID = "", drawEventID = "", defeatEventID = "";
    public string backgroundImgPath = "";
    /// <summary>The player decides even if their character is not part of it</summary>
    public bool forcePlayerInstance = false;
    /// <summary>Only in the combat simulation: its settings</summary>
    public BoardSimulation simulation = null;
    /// <summary>The player may leave before it is over, which makes it a draw</summary>
    [JsonIgnore] public bool canLeave { get { return simulation != null; } }
    public int round = 0;
    public EventInstance sourceEV = null;

    BoardEngine engine = null;
    BoardPlanner planner = null;
    BoardBattle battle = null;
    [JsonIgnore] public BoardEngine Engine { get { Prepare(); return engine; } }
    [JsonIgnore] public BoardPlanner Planner { get { Prepare(); return planner; } }
    [JsonIgnore] public BoardBattle Battle { get { Prepare(); return battle; } }

    [JsonIgnore] public CombatResult Result { get { return (CombatResult)Enum.Parse(typeof(CombatResult), Battle.Result.ToString()); } }
    [JsonIgnore] public bool Ongoing { get { return Battle.Result == BoardResult.Ongoing; } }
    [JsonIgnore] public bool isPlayerInstance { get { return forcePlayerInstance || hasActor(scr_System_CampaignManager.current.Player.RefID); } }
    public bool hasActor(int refID) { return teamA.hasActor(refID) || teamB.hasActor(refID); }
    [JsonIgnore] public string CombatEndEventID
    {
        get
        {
            switch (Battle.Result)
            {
                case BoardResult.Victory: return victoryEventID;
                case BoardResult.Draw: return drawEventID;
                case BoardResult.Defeat: return defeatEventID;
                default: return "";
            }
        }
    }

    static readonly System.Random dice = new System.Random();
    void Prepare()
    {
        if (battle != null) return;
        engine = new BoardEngine(BoardLibrary.Rules, dice.NextDouble);
        planner = new BoardPlanner(engine);
        battle = simulation != null ? BoardBridge.Create(teamA, teamB, simulation.Field(fieldID), dice.NextDouble, simulation) : BoardBridge.Create(teamA, teamB, fieldID, dice.NextDouble);
        battle.Round = round;
        NameActors();
        words = BoardText.For(this);
        engine.StartRound(battle);
    }

    BoardWords words;
    BoardSession session = null;
    /// <summary>The player's side of it: what the combat canvas shows and does</summary>
    [JsonIgnore] public BoardSession Session
    {
        get
        {
            Prepare();
            if (session == null) session = new BoardSession(engine, planner, battle, words) { OnPlayed = After };
            return session;
        }
    }

    /* ---------- names ---------- */

    string[] names;
    /// <summary>First names for the party, numbers for enemies that share a name</summary>
    void NameActors()
    {
        names = new string[battle.Actors.Length];
        var total = new Dictionary<string, int>();
        foreach (var a in battle.Actors)
        {
            names[a.Index] = a.Side == Side.A ? Character(a.Index).FirstName : Character(a.Index).CallName;
            if (a.Side != Side.B) continue;
            total.TryGetValue(names[a.Index], out int n);
            total[names[a.Index]] = n + 1;
        }
        var used = new Dictionary<string, int>();
        foreach (var a in battle.Actors)
        {
            string name = names[a.Index];
            if (a.Side != Side.B || total[name] < 2) continue;
            used.TryGetValue(name, out int n);
            used[name] = n + 1;
            names[a.Index] = $"{name} {n + 1}";
        }
    }
    public Character_Trainable Character(int index) { return (Character_Trainable)Battle.Actors[index].Source; }
    public string GetName(int index) { return index >= 0 && index < Battle.Actors.Length ? names[index] : " - "; }

    /* ---------- rounds ---------- */

    /// <summary>Play the round with this plan for the party, then start the next one</summary>
    public BoardRound Play(PartyPlan plan)
    {
        Prepare();
        if (!Ongoing) return null;
        var played = engine.Simulate(battle, battle.EnemyPlan, plan.Orders(), plan.ExtraOrders(), false, true);
        After(played);
        if (Ongoing) engine.StartRound(battle);
        return played;
    }
    /// <summary>A round was played, or everyone left was let go: the characters take what happened to them</summary>
    void After(BoardRound played)
    {
        bool rounds = battle.Round > round; // nothing was played if they were only let go
        BoardBridge.ApplyDamage(battle);
        if (rounds) AwardExperience(played);
        round = battle.Round;
        if (!Ongoing) scr_System_CampaignManager.current.Combat.NotifyCombatEnd(this);
    }
    /// <summary>Stop here, see canLeave</summary>
    public void Abandon()
    {
        if (!Ongoing) return;
        battle.Result = BoardResult.Draw;
        scr_System_CampaignManager.current.Combat.NotifyCombatEnd(this);
    }
    public PartyPlan AutoPlan()
    {
        var foes = Battle.Able(Side.B);
        return planner.Auto(battle, planner.Fresh(battle, foes.Count > 0 ? foes[0].Index : -1));
    }

    /// <summary>Both sides decide on their own until it is over. For fights without the player</summary>
    public void PlayToEnd()
    {
        var log = new List<string> { $"BoardFight on [{Battle.Field.ID}]: {TeamToString(Side.A)} vs {TeamToString(Side.B)}" };
        while (Ongoing)
        {
            if (BoardEngine.LetFlee(battle)) { After(null); log.Add("the rest fled"); break; }
            int number = battle.Round + 1;
            var played = Play(AutoPlan());
            log.Add($"-- round {number}");
            foreach (var w in played.Steps) if (!w.Hidden) log.Add(words.Line(w));
            foreach (var m in played.Moves) log.Add($"{names[m.Actor]}: column {m.From + 1} -> {(m.To < 0 ? "off the field" : (m.To + 1).ToString())}, after action {m.Slot + 1}");
        }
        log.Add($"{battle.Result} after {battle.Round} rounds: {TeamToString(Side.A)} vs {TeamToString(Side.B)}");
        Debug.Log(string.Join("\n", log));
    }
    string TeamToString(Side side)
    {
        var l = new List<string>();
        foreach (var a in battle.Actors) if (a.Side == side) l.Add($"{names[a.Index]} {a.Hp}/{a.MaxHp}{(a.Rider >= 0 ? " (ridden)" : "")}{(a.Escaped ? " (fled)" : a.Subdued ? " (subdued)" : "")}");
        return string.Join(", ", l);
    }

    /* ---------- experience ---------- */

    /// <summary>One point for every attack that landed, in the skill it was made with</summary>
    void AwardExperience(BoardRound played)
    {
        foreach (var w in played.Steps)
        {
            if (!w.Action.IsAttack || (w.Result != StepResult.Hit && w.Result != StepResult.Blocked)) continue;
            string skill = !w.Action.IsShot ? "melee" : w.Weapon != null ? w.Weapon.Skill : "";
            if (skill != "") Character(w.Owner).Skills.AddExperienceByID("experience_" + skill, 1);
        }
    }
}
