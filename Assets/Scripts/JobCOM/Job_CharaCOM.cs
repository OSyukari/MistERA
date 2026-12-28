using System;
using System.Collections.Generic;
using System.ComponentModel;
using Newtonsoft.Json;
using UnityEngine;

[System.Serializable]
public class Job_CharaCOM : Job
{
    [JsonIgnore] public override bool MemoryEntrySoftMerge { get { return true; } }
    [JsonProperty] protected int charaRefID;
    private Character_Trainable ownerPointer = null;

    [JsonIgnore] public Character_Trainable Owner { get { if (ownerPointer == null) ownerPointer = scr_System_CampaignManager.current.FindInstanceByID(charaRefID);
            return ownerPointer;
        } }

    private Room_Instance parentRoomRef = null;
    [JsonIgnore]
    public override string DisplayName
    {
        get
        {
            return $"Interacting with {Owner.CallName}";
        }
    }
    [JsonIgnore] public override Room_Instance ParentRoom { get
        {
            return scr_System_CampaignManager.current.GetCharaRoomInstance(charaRefID);
        } }
    [JsonIgnore] public override int targetActorRef { get { return this.charaRefID; } }

    /// <summary>
    /// Used for serializer. DO NOT CALL THIS MANUALLY!!!!
    /// </summary>
    public Job_CharaCOM():base() { }

    // Injection registers the current AP before its opening description is evaluated.
    public bool HasPreviousCommandForDescription(ActionPackage current, string id, int doer, int receiver)
    {
        foreach (var previous in packages_previous)
        {
            if (previous == current || !previous.Ticked || !previous.executeSuccessful) continue;
            if (previous.targetCOM?.ID == id && previous.DoerRefs.Contains(doer) && previous.ReceiverRefs.Contains(receiver))
                return true;
        }
        return false;
    }

    public Job_CharaCOM(int charaRefID) : base()
    {
        this.charaRefID = charaRefID;
    }

    public override bool UpdateActorPackage(Character_Trainable c, out string ss)
    {
        ss = "("+Owner.FirstName+" interaction status): ";

        //Debug.LogError("(" + Owner.FirstName + " interaction status UPDATE)");

        var temp = packages_current.FindAll(x => x.actorRefs.Contains(c.RefID));
        if (temp.Count > 0)
        {
            ss += "actor aready have current package, ";
            foreach (var i in temp)
            {
                ss += i.DisplayName;
            }
            return true;
        }

        List<ActionPackage> tempList = packages_previous.FindAll(x => x.actorRefs.Contains(c.RefID));

        if (tempList.Exists(x => x.Duration > 0))
        {
            ss += "actor aready have ongoing previous package";
            return true;
        }
        else if (actorJobComplete.Contains(c.RefID) || c.RefID == 0)
        {
            ss += "actor have completed job, releasing";
            return false;
        }

        Room_Instance charaRoom = scr_System_CampaignManager.current.GetCharaRoomInstance(c.RefID);
        if (charaRoom.RefID != ParentRoom.RefID )
        {   // need pathing
            if (!hasActivePathing(c.RefID))
            {
                ActionPackage_PathTo package = new ActionPackage_PathTo(this, c.RefID, ParentRoom.RefID);
                if (!package.Validate())
                {
                    // Debug.LogError("Pathto package validation failed");
                    ss += "actor pathing package creation failed ||";
                    return false;
                }
                ss += "actor pathing created ||";
                AddPackage(new List<ActionPackage>() { package });
                return true;
            }
            else
            {
                ss += "already pathing||";
                return true;
            }
        }
        else if (c.ScopeRef != Owner.ScopeRef)
        {   // an interaction never crosses a divider: step out of c's own divider, then into Owner's
            if (c.ScopeRef != -1)
            {
                if (FurnitureOccupancyUtility.TryLeaveDividerForJob(c))
                {
                    ss += "actor leaving divider ||";
                    return true;
                }
                ss += "actor cannot leave divider, releasing ||";
                return false;
            }
            var divider = Owner.FurnitureLocation;
            if (divider == null || !divider.IsDivider)
            {
                ss += "target scope unresolved, releasing ||";
                return false;
            }
            if (divider.hasActivePackge(c.RefID, FurnitureOccupancyUtility.COM_DividerEnter))
            {
                ss += "actor entering divider ||";
                return true;
            }
            var enter = FurnitureOccupancyUtility.MakeDividerPackage(divider, c, true);
            if (enter == null)
            {
                ss += "actor divider enter package creation failed ||";
                return false;
            }
            divider.AddPackage(new List<ActionPackage>(1) { enter });
            ss += "actor divider enter created ||";
            return true;
        }
        else
        {
            COM desiredCOM = getActorPriorityCOM(c.RefID);
            if (desiredCOM == null) 
            {
                ss += "|actor has no desired com registered, abandoning|";
                return false;
            }else if (allusableCOMs.Find(x=>x.ID == desiredCOM.ID) == null)
            {
                ss += "|job does not offer in allusableCOM "+desiredCOM.ID+"|";
                return false;
            }
            // A same-room approach can arrive without a room interrupt. Never run the normal
            // initiation package on top of the solo participant's encounter.
            else if (desiredCOM.comTags.Contains("initSex") && SleepSexUtility.TryAnimalArrival(c, Owner))
            {
                actorJobComplete.Add(c.RefID);
                return false;
            }
            else if (desiredCOM.comTags.Contains("initSex") && Owner == scr_System_CampaignManager.current.Player
                && SleepSexUtility.TryHandOffToPlayer(c, Owner))
            {   // an NPC's sex initiation on the player: the player's own event decides (Docs/SleepSex plan §5.6)
                ss += "|initiating sex with the player - handed to the player's event, releasing|";
                actorJobComplete.Add(c.RefID);
                return false;
            }
            else if (desiredCOM.comTags.Contains(HeatApproachUtility.Tag_HeatApproach) && Owner == scr_System_CampaignManager.current.Player
                && HeatApproachUtility.TryHandOffToPlayer(c, Owner, desiredCOM))
            {   // an NPC's heat step on the awake player: the player decides (Docs/Heat/Plan_HeatApproach.md §7)
                ss += "|heat step on the player - handed to the player's event, releasing|";
                actorJobComplete.Add(c.RefID);
                return false;
            }
            else
            {
                var doers = new List<int>(1) { c.RefID };
                var receivers = new List<int>(1) { Owner.RefID };
                ActionPackage newP = desiredCOM.MakePackage(this, doers, receivers, -1)
                    ?? new ActionPackage_Interaction(this, desiredCOM, doers, receivers, -1);
                // the player allowed this heat step (OnNPCHeatApproachPlayer): accepted without a roll
                if (desiredCOM.comTags.Contains(HeatApproachUtility.Tag_HeatApproach) && HeatApproachUtility.ConsumePlayerAllowed(c))
                    newP.acceptOnNextRequest = true;
                if (!newP.Validate())
                {
                    ss += "cannot pass package validation, releasing: " + newP.FailureReason + " " + String.Join("; ", newP.tooltip);
                    //Debug.Log("Package did not pass validation, releasing actor [" + c.FirstName + "]");
                    actorRefID.Remove(c.RefID);
                    return false;
                }
                else
                {
                    if (newP.IsSexSceneEntry && !newP.PrepareSexSceneEntry(out var reason))
                    {
                        ss += "cannot prepare sex scene entry, releasing: " + LocalizeDictionary.QueryThenParse(reason);
                        actorRefID.Remove(c.RefID);
                        return false;
                    }
                    AddPackage(new List<ActionPackage>() { newP });
                    //validJobCOMs.Remove(jobCOM);
                    ss += "adding package " + newP.DisplayName;
                    return true;
                }
            }
        }

    }

    public override void DisposeInternal()
    {
        base.DisposeInternal();
        this.ownerPointer = null;
        this.parentRoomRef = null;
    }

    protected override List<COM> UpdateAllUsableCOMs()
    {
        return scr_System_Serializer.current.index_COM.LIST.FindAll(x => (    x.comTags.Contains("touch")
                                                                            || x.comTags.Contains("service")
                                                                            || x.comTags.Contains("interaction")
                                                                            || x.comTags.Contains("action"))  && !x.comTags.Contains("sex") && !x.comTags.Contains("player"));
    }
    public override void AddActor(int charaRef, string priorityCOMID = "", string priorityCOMTag = "")
    {
        if (charaRef == this.charaRefID) return;
        // Job.AddPackage re-registers a package's actors with no command (its pathing package too): an actor already here
        // keeps the command it came for - else the trip ends in a random interaction instead of the requested one
        if (string.IsNullOrEmpty(priorityCOMID) && string.IsNullOrEmpty(priorityCOMTag) && actorRefID.Contains(charaRef)) return;
        base.AddActor(charaRef, priorityCOMID, priorityCOMTag);


       // Debug.Log("Actor "+charaRef+" "+scr_System_CampaignManager.current.FindInstanceByID(charaRef).FirstName+" registered command "+priorityCOMID+" on actor "+Owner.FirstName);
    }

    [JsonIgnore] public bool isActive
    {
        get
        {
            return packages_previous.Count > 0 || packages_completed.Count > 0;
            return (packages_current.Count > 0 || packages_previous.Count > 0);
        }
    }
    [NonSerialized][JsonIgnore] protected bool updatePrep = false;
    /*
    protected override void InternalJobUpdate()
    {
        if (Owner.CurrentJob != null && updatePrep && !isActive)
        {
            //Debug.LogError("JobCharaCOM internalUpdate !isActive");
            Owner.CurrentJob.ReregisterPackages();
            updatePrep = false;
        }
    }*/

    public override void PostUpdateTime()
    {
        int prevCount = this.packages_previous.Count;
        base.PostUpdateTime();
        if (this.packages_previous.Count != prevCount)
        {
            Owner.NotifyJobStateChange();
        }
        //Debug.Log($"{Owner.FirstName} Characom postupdate {prevCount} {this.packages_previous.Count} isActive? {this.isActive} lastInteracted {GetLastInteractedActorRefs(Owner.RefID).Count}");
    }

    public override void PreUpdateTime(int currentMinute)
    {

        base.PreUpdateTime(currentMinute);
        if (packages_previous.Count > 0) updatePrep = true;
        
    }

    public override string GetJobDescription(int charaRef)
    {
        List<string> names = new List<string>();
        foreach (var i in GetLastInteractedActorRefs(charaRef))
        {
            var c = scr_System_CampaignManager.current.FindInstanceByID(i);
            if (c != null) names.Add(c.FirstName);
        }
        if (names.Count == 0 && packages_completed.Count > 0)
        {
            for (int pIdx = packages_completed.Count - 1; pIdx >= 0; pIdx--)
            {
                var pkg = packages_completed[pIdx];
                if (pkg == null || !pkg.actorRefs.Contains(charaRef)) continue;
                for (int aIdx = 0; aIdx < pkg.actorRefs.Count; aIdx++)
                {
                    int otherRef = pkg.actorRefs[aIdx];
                    if (otherRef == charaRef) continue;
                    var c = scr_System_CampaignManager.current.FindInstanceByID(otherRef);
                    if (c != null && !names.Contains(c.FirstName)) names.Add(c.FirstName);
                }
                if (names.Count > 0) break;
            }
        }

        List<ActionPackage> ps = packages_previous.FindAll(x => x.actorRefs.Contains(charaRef));
        if (ps.Count == 0 && packages_completed.Count > 0)
            ps = packages_completed.FindAll(x => x.actorRefs.Contains(charaRef));

        if (names.Count == 0)
        {
            for (int pIdx = ps.Count - 1; pIdx >= 0; pIdx--)
            {
                if (ps[pIdx] != null && !string.IsNullOrEmpty(ps[pIdx].DisplayName))
                    return ps[pIdx].DisplayName;
            }
            return "";
        }

        List<string> tags = new List<string>();
        foreach (var p in ps) tags.AddRange(p.ComTags);
        Utility.DistinctInPlace(tags);
        if (tags.Contains("unsafe")) return LocalizeDictionary.QueryThenParse("chara_currentjob_charaCOM_unsafe").Replace("$target$", String.Join(",", names));
        else if (tags.Contains("safe")) return LocalizeDictionary.QueryThenParse("chara_currentjob_charaCOM_touch").Replace("$target$", String.Join(",", names));
        else return LocalizeDictionary.QueryThenParse("chara_currentjob_charaCOM").Replace("$target$", String.Join(",", names));
    }

    [JsonIgnore]
    public override I_IsJobGiver FactionOwner
    {
        get
        {
            return Owner.FactionManager.CurrentlyActiveFaction;
        }
        set
        {

            Debug.LogError("Error setting Job_CharaCOM FactionOwner");

        }
    }

    /// <summary>
    /// Job_CharaCOM has no real "employer" - unlike scheduled/furniture jobs, item use through free/self
    /// commands should be able to draw from any faction the acting character actually has access to: home
    /// faction(s) unconditionally; a work faction if they manage it or are a plain member currently
    /// on-shift there; or wherever they're physically standing right now (locale), provided they're
    /// actually a member there too (merely being physically present in someone else's territory doesn't
    /// grant access). This is resolved per actor - not against Owner (the character this job is about,
    /// i.e. the interaction's receiver) - since a doer/receiver/master each have their own home/work/
    /// locale factions.
    /// </summary>
    public override List<I_IsJobGiver> GetValidInventoryFactions(Character_Trainable actor)
    {
        if (actor == null) return new List<I_IsJobGiver>();

        var list = new List<I_IsJobGiver>();
        foreach (var f in actor.FactionManager.HomeFactions)
            if (f != null && !list.Contains(f)) list.Add(f);
        foreach (var f in actor.FactionManager.WorkFactions)
        {
            if (f == null || list.Contains(f)) continue;
            bool eligible = f.isCharaManager(actor) || (f.isMember(actor.RefID) && f == actor.FactionManager.CurrentlyActiveFaction);
            if (eligible) list.Add(f);
        }
        var locale = actor.FactionManager.CurrentLocaleFaction;
        if (locale != null && !list.Contains(locale) && locale.isMember(actor.RefID)) list.Add(locale);

        return list;
    }

}

