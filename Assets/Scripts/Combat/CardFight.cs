using System;
using System.Collections.Generic;
using CardCombat;
using Newtonsoft.Json;
using UnityEngine;

/// <summary>
/// One running fight of the card combat, the counterpart of BoardFight. Held by CombatManager and saved with it: a fight loaded from a save
/// goes on in the same round with the characters' current HP, everyone back at their start column with a new hand.
/// </summary>
public class CardFight
{
    public TeamComposition teamA = new TeamComposition(), teamB = new TeamComposition();
    public string victoryEventID = "", drawEventID = "", defeatEventID = "";
    public string backgroundImgPath = "";
    /// <summary>The player decides even if their character is not part of it</summary>
    public bool forcePlayerInstance = false;
    /// <summary>Only in the combat simulation: its settings. Of them the skill levels count here</summary>
    public BoardSimulation simulation = null;
    /// <summary>The player may leave before it is over, which makes it a draw</summary>
    [JsonIgnore] public bool canLeave { get { return simulation != null; } }
    public int round = 0;
    public EventInstance sourceEV = null;

    bool left = false;
    CardBattle battle = null;
    CardWords words = null;
    [JsonIgnore] public CardBattle Battle { get { Prepare(); return battle; } }

    [JsonIgnore] public CombatResult Result
    {
        get
        {
            if (left) return CombatResult.Draw;
            switch (Battle.Result)
            {
                case CardResult.Victory: return CombatResult.Victory;
                case CardResult.Defeat: return CombatResult.Defeat;
                default: return CombatResult.Ongoing;
            }
        }
    }
    [JsonIgnore] public bool Ongoing { get { return Result == CombatResult.Ongoing; } }
    [JsonIgnore] public bool isPlayerInstance { get { return forcePlayerInstance || hasActor(scr_System_CampaignManager.current.Player.RefID); } }
    public bool hasActor(int refID) { return teamA.hasActor(refID) || teamB.hasActor(refID); }
    [JsonIgnore] public string CombatEndEventID
    {
        get
        {
            switch (Result)
            {
                case CombatResult.Victory: return victoryEventID;
                case CombatResult.Draw: return drawEventID;
                case CombatResult.Defeat: return defeatEventID;
                default: return "";
            }
        }
    }

    static readonly System.Random dice = new System.Random();
    void Prepare()
    {
        if (battle != null) return;
        battle = CardBridge.Create(teamA, teamB, dice.NextDouble, simulation);
        if (round > 0) battle.Round = round;
        NameFighters();
        words = new CardWords { Query = key => LocalizeDictionary.QueryThenParse(key), ActorName = GetName };
    }

    CardSession session = null;
    /// <summary>The player's side of it: what the combat canvas shows and does</summary>
    [JsonIgnore] public CardSession Session
    {
        get
        {
            Prepare();
            if (session == null) session = new CardSession(CardBridge.Engine, battle, words) { OnPlayed = After };
            return session;
        }
    }

    /* ---------- names ---------- */

    string[] names;
    /// <summary>First names for the party, numbers for enemies that share a name</summary>
    void NameFighters()
    {
        names = new string[battle.Fighters.Length];
        var total = new Dictionary<string, int>();
        foreach (var f in battle.Fighters)
        {
            var c = (Character_Trainable)f.Source;
            names[f.Index] = f.Side == 0 ? c.FirstName : c.CallName;
            if (f.Side == 0) continue;
            total.TryGetValue(names[f.Index], out int n);
            total[names[f.Index]] = n + 1;
        }
        var used = new Dictionary<string, int>();
        foreach (var f in battle.Fighters)
        {
            string name = names[f.Index];
            if (f.Side == 0 || total[name] < 2) continue;
            used.TryGetValue(name, out int n);
            used[name] = n + 1;
            names[f.Index] = $"{name} {n + 1}";
        }
    }
    public Character_Trainable Character(int index) { return (Character_Trainable)Battle.Fighters[index].Source; }
    public string GetName(int index) { return index >= 0 && index < Battle.Fighters.Length ? names[index] : "-"; }

    /* ---------- rounds ---------- */

    /// <summary>A step was played or a round ended: the characters take what happened to them</summary>
    void After()
    {
        CardBridge.ApplyDamage(battle);
        AwardExperience();
        round = battle.Round;
        if (!Ongoing) scr_System_CampaignManager.current.Combat.NotifyCombatEnd(this);
    }
    /// <summary>Stop here, see canLeave</summary>
    public void Abandon()
    {
        if (!Ongoing) return;
        left = true;
        scr_System_CampaignManager.current.Combat.NotifyCombatEnd(this);
    }

    /// <summary>Both sides decide on their own until it is over. For fights without the player</summary>
    public void PlayToEnd()
    {
        Prepare();
        var engine = CardBridge.Engine;
        var planner = new CardPlanner(engine);
        for (int i = 0; i < 1000 && battle.Result == CardResult.Ongoing; i++)
        {
            planner.AutoSearch(battle);
            planner.Auto(battle, true);
            if (CardEngine.CanResolve(battle)) engine.ResolveCombat(battle);
            else if (CardEngine.Done(battle)) engine.EndRound(battle);
            else engine.Resolve(battle);
            while (battle.Retarget != null) engine.Retarget(battle, battle.Retarget.Choices[0]);
            After();
        }
        if (battle.Result == CardResult.Ongoing) Abandon(); // nobody gets anywhere
        var log = new List<string> { $"CardFight: {TeamToString(0)} vs {TeamToString(1)}" };
        int step = -1;
        foreach (var e in battle.Log)
        {
            if (e.Round * 1000 + e.Step != step) log.Add($"-- round {e.Round}, step {e.Step}");
            step = e.Round * 1000 + e.Step;
            log.Add(words.Line(e));
        }
        log.Add($"{Result} after {battle.Round} rounds");
        Debug.Log(string.Join("\n", log));
    }
    string TeamToString(int side)
    {
        var l = new List<string>();
        foreach (var f in battle.Fighters) if (f.Side == side) l.Add($"{names[f.Index]} {f.Hp}/{f.MaxHp}{(f.Fled ? " (fled)" : "")}");
        return string.Join(", ", l);
    }

    /* ---------- experience ---------- */

    /// <summary>Lines of the log that were looked at already</summary>
    int counted = 0;
    /// <summary>One point for every attack that landed or was guarded, in the skill it was made with</summary>
    void AwardExperience()
    {
        for (; counted < battle.Log.Count; counted++)
        {
            var e = battle.Log[counted];
            if (e.Event != CardEvent.Action || e.Use != CardUse.Attack || (e.Result != CardOutcome.Hit && e.Result != CardOutcome.Blocked)) continue;
            var f = battle.Fighters[e.Fighter];
            if (f.Side != 0) continue;
            bool shot = e.Kind == CardKind.Shoot && e.HitID == null; // otherwise the fists
            Character(e.Fighter).Skills.AddExperienceByID(shot ? f.Weapon.Skill.Replace("skill_", "experience_") : "experience_melee", 1);
        }
    }
}
