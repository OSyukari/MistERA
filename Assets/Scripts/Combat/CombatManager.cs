using System.Collections.Generic;
using UnityEngine;
using System;
using Newtonsoft.Json;
using System.Linq;
using System.Reflection;

[System.Serializable]
public class TeamTemplate
{
    public string ID = "";
    public List<string> frontline = new List<string>();
    public List<string> support = new List<string>();
    /// <summary>
    /// Battlefield of the new combat, see Index_BoardCombat.fields. Empty = open ground
    /// </summary>
    public string field = "";
    /// <summary>
    /// this will only be used when generating actual encounter in a team
    /// </summary>
    public List<ItemEntry> inventory = new List<ItemEntry>();
    [JsonIgnore]
    public string Name
    { get
        {
            return LocalizeDictionary.QueryThenParse(this.ID);
        } }
}

public class TeamComposition
{

    public List<int> frontline = new List<int>();
    public List<int> support = new List<int>();
    public List<int> others = new List<int>();

    public void NotifyAddActor()
    {
        this._actors = null;
        this._actorCache = null;
    }

    protected List<int> _actorCache = null;
    [JsonIgnore]
    public List<int> ActorRefs
    {
        get
        {
            if (_actorCache == null)
            {
                _actorCache = new List<int>();
                _actorCache.AddRange(frontline);
                _actorCache.AddRange(support);
            }

            return _actorCache;
        }
    }

    List<Character_Trainable> _actors = null;
    [JsonIgnore]
    public List<Character_Trainable> Actors
    {
        get
        {
            if ( _actors == null)
            {
                _actors = new List<Character_Trainable>();
                foreach(var i in ActorRefs) _actors.Add(scr_System_CampaignManager.current.FindInstanceByID(i));
            }
            return _actors;
        }
    }

    public bool hasActor(int actorId)
    {
        return ActorRefs.Contains(actorId);
    }

    public void Clear()
    {
        this.frontline.Clear();
        this.support.Clear();
        this._actors = null;
        this._actorCache = null;
    }
}


[System.Serializable]
public class CombatManager
{
    [SerializeField]
    [JsonProperty]
    protected List<CombatInstance> activeInstances = new List<CombatInstance>();

    protected CombatInstance _playerInstance = null;
    [JsonIgnore]
    public CombatInstance PlayerCombatInstance { get
    {
        if (_playerInstance == null) _playerInstance = activeInstances.Find(x => x.isPlayerInstance && x.Ongoing);
        return _playerInstance;
    } }

    /// <summary>Fights of the new combat (Docs/Combat/Plan_UnityPort.md)</summary>
    [JsonProperty]
    protected List<BoardFight> boardFights = new List<BoardFight>();

    /// <summary>The player's running fight in the new combat, null if there is none</summary>
    [JsonIgnore]
    public BoardFight PlayerBoardFight
    {
        get
        {
            foreach (var f in boardFights) if (f.isPlayerInstance && f.Ongoing) return f;
            return null;
        }
    }

    /// <summary>Fights of the card combat (Docs/Combat/Plan_CardsUnityPort.md)</summary>
    [JsonProperty]
    protected List<CardFight> cardFights = new List<CardFight>();

    /// <summary>The player's running fight in the card combat, null if there is none</summary>
    [JsonIgnore]
    public CardFight PlayerCardFight
    {
        get
        {
            foreach (var f in cardFights) if (f.isPlayerInstance && f.Ongoing) return f;
            return null;
        }
    }

    public void NotifyCombatEnd(CombatInstance instance)
    {
        activeInstances.Remove(instance);
        if (_playerInstance == instance) _playerInstance = null;
        AfterCombat(instance.Result, instance.CombatEndEventID, instance.isPlayerInstance, instance.teamA, instance.teamB, instance.sourceEV);
    }
    public void NotifyCombatEnd(BoardFight fight)
    {
        boardFights.Remove(fight);
        AfterCombat(fight.Result, fight.CombatEndEventID, fight.isPlayerInstance, fight.teamA, fight.teamB, fight.sourceEV);
    }
    public void NotifyCombatEnd(CardFight fight)
    {
        cardFights.Remove(fight);
        AfterCombat(fight.Result, fight.CombatEndEventID, fight.isPlayerInstance, fight.teamA, fight.teamB, fight.sourceEV);
    }

    void AfterCombat(CombatResult result, string endEVID, bool isPlayerInstance, TeamComposition teamA, TeamComposition teamB, EventInstance sourceEV)
    {
        if (sourceEV != null && sourceEV.FunctionCalls.ContainsKey("AddEventMessagePostResolve"))
        {
            var resultString = LocalizeDictionary.QueryThenParse($"exp_event_combat_{result}");
            sourceEV.AppendStrings.Add("AddEventMessagePostResolve", new List<string>() { resultString });
            foreach(var func in sourceEV.FunctionCalls["AddEventMessagePostResolve"])
            {
                func.Invoke();
            }
        }


        if (endEVID != "")
        {
            var CombatEndEv = new EventInstance(null, endEVID, "", 50, false);
            List<Character_Trainable> Aparty = new List<Character_Trainable>(teamA.Actors), Bparty = new List<Character_Trainable>(teamB.Actors);
            CombatEndEv.Self = isPlayerInstance ? scr_System_CampaignManager.current.Player : null;

            if (sourceEV != null)
            {
                CombatEndEv.Targets = sourceEV.Targets;
            }
            else
            {
                CombatEndEv.Targets.Add("party", Aparty);
                CombatEndEv.Targets.Add("enemy", Bparty);
            }


            CombatEndEv.LoadNext(endEVID, "");
            scr_System_CampaignManager.current.RegisterViewChangeEventCallback(CombatEndEv);
        }
    }

    public bool isCharaInCombat(int charaRef)
    {
        foreach (CombatInstance instance in activeInstances)
        {
            if (instance.hasActor(charaRef)) return true;
        }
        foreach (var fight in boardFights) if (fight.hasActor(charaRef)) return true;
        foreach (var fight in cardFights) if (fight.hasActor(charaRef)) return true;
        return false;
    }

    [JsonProperty] protected Dictionary<string ,List<int>> combatDummyRefIDs = new Dictionary<string ,List<int>>();
    Dictionary<int, Character_Trainable> combatDummyRefs = null;

    [JsonIgnore]
    public Character_Trainable Dummy { get
    {
        return GetCombatDummy("Campaign1_86_Lerche");
    } }

    public Character_Trainable GetCombatDummy(string baseID, List<int> generatedIDs = null)
    {
        if (!combatDummyRefIDs.ContainsKey(baseID)) combatDummyRefIDs.Add(baseID, new List<int>() {});
            
        if (combatDummyRefs == null)
        {
            combatDummyRefs = new Dictionary<int, Character_Trainable>();
            foreach(var list in combatDummyRefIDs.Values)
            {
                foreach(var entry in list)
                {
                    combatDummyRefs.Add(entry, scr_System_CampaignManager.current.FindInstanceByID(entry));
                }
            }
        }

        var refList = combatDummyRefIDs[baseID];
        if (refList.Count < 1 || (generatedIDs != null && refList.Except(generatedIDs).ToList().Count < 1))
        {
            var chara = scr_System_CampaignManager.current.InstantiateCharacter_FromBaseID(baseID, scr_System_CampaignManager.current.StasisRoom);
            if (chara == null)
            {
                // unique generator with every candidate already alive outside stasis
                Debug.LogWarning($"GetCombatDummy: could not generate dummy for [{baseID}], skipping");
                return null;
            }

            refList.Add(chara.RefID);
            combatDummyRefs.Add(chara.RefID, chara);
            return chara;
        }
        else
        {
            if (generatedIDs != null)
            {
                var list = refList.Except(generatedIDs).ToList();
                return combatDummyRefs[ list[0]];
            }
            else
            {
                return combatDummyRefs[ refList[0]];
            }
        }
    }


    public void EndOngoingCombatWith(int charaRef)
    {
        for(int i = activeInstances.Count() - 1; i >= 0; i--)// (CombatInstance instance in activeInstances)
        {
            if (activeInstances[i].hasActor(charaRef)) 
            {
                EndInstance(activeInstances[i]);
            }
        }
    }

    public void EndInstance(CombatInstance instance)
    {

    }

    /// <summary>
    /// newCombat: use the new combat on this field. The player's fight waits in PlayerBoardFight for whoever started it to open its canvas
    /// (scr_Canvas_BoardCombat), any other plays itself to the end. simulation: only from the combat simulation.<br/>
    /// cardCombat: use the card combat instead, the same way with PlayerCardFight and scr_Canvas_CardCombat
    /// </summary>
    public void StartCombat(TeamComposition teamA, TeamComposition teamB, string victoryEvID, string drawEvID, string defeatEvID, EventInstance source = null, bool forcePlayerInstance = false, bool newCombat = false, string fieldID = "", BoardSimulation simulation = null, bool cardCombat = false)
    {
        var nameA = new List<string>();
        var nameB = new List<string>();
        foreach (var act in teamA.Actors)
        {
            if (isCharaInCombat(act.RefID))
            {
                Debug.LogError($"StartCombat error, charaRef {act} already in combat");
                return;
            }
            else nameA.Add(act.FirstName);
        }
        foreach (var act in teamB.Actors)
        {
            if (isCharaInCombat(act.RefID))
            {
                Debug.LogError($"StartCombat error, charaRef {act} already in combat");
                return;
            }
            else nameB.Add(act.FirstName);
        }

        Debug.Log($"Starting combat with [{String.Join(" ", nameA)}] vs [{String.Join(" ", nameB)}]");
        
        var faction = UtilityEX.GetActiveFactionFrom(teamA.Actors);
        var imgpath = faction is Manageable_Party ? (faction as Manageable_Party).BackgroundImagePath : "";
        if (imgpath == "") imgpath = scr_System_CampaignManager.current.CurrentRoom.Base.roomImagePath;

        if (cardCombat)
        {
            var fight = new CardFight
            {
                teamA = teamA, teamB = teamB, sourceEV = source, backgroundImgPath = imgpath, forcePlayerInstance = forcePlayerInstance,
                victoryEventID = victoryEvID, drawEventID = drawEvID, defeatEventID = defeatEvID, simulation = simulation
            };
            cardFights.Add(fight);
            if (!fight.isPlayerInstance) fight.PlayToEnd();
            return;
        }

        if (newCombat)
        {
            var fight = new BoardFight
            {
                teamA = teamA, teamB = teamB, fieldID = fieldID, sourceEV = source, backgroundImgPath = imgpath, forcePlayerInstance = forcePlayerInstance,
                victoryEventID = victoryEvID, drawEventID = drawEvID, defeatEventID = defeatEvID, simulation = simulation
            };
            boardFights.Add(fight);
            if (!fight.isPlayerInstance) fight.PlayToEnd();
            return;
        }

        var cinst = new CombatInstance(teamA, teamB, true, source);
        cinst.victoryEventID = victoryEvID;
        cinst.drawEventID = drawEvID;
        cinst.defeatEventID = defeatEvID;
        cinst.forcePlayerInstance = forcePlayerInstance;
        cinst.backgroundImgPath = imgpath;

        this.activeInstances.Add(cinst);

        Update();
        
    }

    protected void Update()
    {
        foreach(var inst in this.activeInstances)
        {
            if (!inst.Ongoing) continue;
            inst.Run();
        }
    }


}
