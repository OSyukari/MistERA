using Newtonsoft.Json;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using UnityEngine;
using static ActionPackageRecords;


public class KojoCollector : I_ResultStorage, I_Records
{

    [JsonIgnore]
    public string Dump
    {
        get
        {
            List<string> dump = new List<string>();
            if (collect != null) collect.DumpMessage(dump);
            return $"KojoCollector: {String.Join("\n", dump)}";
        }
    }
    public bool IsRelevantActor(int i)
    {
        return RelevantActorRefs.Contains(i);
    }
    public bool IsRelevantActor(ActorRecord i)
    {
        if (i == null) return false;
        return IsRelevantActor(i.refID_overwrite != -1 ? i.refID_overwrite : i.refID);
    }
    [JsonIgnore]
    public bool IsSingleActor
    {
        get
        {
            return RelevantActorRefs.Count == 1;
        }
    }
    [JsonIgnore] public bool isrecording = false;
    [JsonIgnore] public bool isRecording { get { return isrecording; } }
    public VisibilityLevel Visibility = VisibilityLevel.Roomwide;

    public void SetVisibleToAll()
    {
        this.relevantActorRefs.Clear();
    }
    [JsonProperty] protected List<int> relevantActorRefs = new List<int>();
    List<int> relevantActorRefsOverride = null;
    [JsonIgnore]
    public List<int> RelevantActorRefs
    {
        get
        {
            return relevantActorRefsOverride != null ? relevantActorRefsOverride : relevantActorRefs;
        }
    }
    public bool autoAnimate = false;
    [JsonIgnore]
    public bool isValid
    {
        get
        {
            if (collect == null) return false;
            var dump = new List<string>();
            DumpMessage(dump);
            return dump.Count > 0;
        }
    }

    /// <summary>
    /// Recursively collects every non-empty message carried by this collector's result tree
    /// (its own message plus every next, at any depth) instead of callers reading collect.message/.nexts directly.
    /// </summary>
    public void DumpMessage(List<string> list)
    {
        if (collect != null) collect.DumpMessage(list);
    }
    public void LoadRelevantActors(List<int> list)
    {
        if (list == null) return;
        relevantActorRefs.AddRange(list);
        Utility.DistinctInPlace(relevantActorRefs);
    }
    public bool DirectlyRelated(Character_Trainable c)
    {
        return c == null || Owner == c || Target == c || doerRef == c.RefID || receiverRef == c.RefID;
    }

    [JsonIgnore]
    public bool requestAccepted
    {
        get
        {
            return this.isRequestAccepted;
        }
    }
    [JsonIgnore]
    public bool HasPermission
    {
        get
        {
            return this.hasPermission;
        }
    }
    [JsonProperty] public bool hasCoercedPermission = false;
    [JsonIgnore]
    public bool HasCoercedPermission
    {
        get
        {
            return this.hasCoercedPermission;
        }
    }
    internal Character_Trainable ResolveEffectiveMaster()
    {
        if (sourceEP != null) return sourceEP.EffectiveMaster;
        if (masterRef >= 0) return scr_System_CampaignManager.current?.FindInstanceByID(masterRef);
        return null;
    }
    [JsonIgnore]
    public bool isForced
    {
        get
        {
            return this.IsForced;
        }
    }

    public string tooltip = "";
    /// <summary>Optional ordered kojo keys (e.g. topicID -> moodKeyword -> default) tried before normal command lookup.</summary>
    [JsonIgnore] public List<string> kojoFallbackKeys = null;
    public bool VisibleTo(Character_Trainable c, Room_Instance room = null)
    {
        if (c == null) return true;
        if (collect == null) return false;
        if (Visibility == VisibilityLevel.Global) return true;
        if (room != null && !room.RoomChara.Contains(c)) return false;
        var actlist = RelevantActorRefs;
        if (DirectlyRelated(c)) return true;
        // said behind a stall's door (room divider blocking visibility) - no actor of it is seen
        if (room != null && MapUtility.NoneVisibleTo(c, actlist))
        {
            if (scr_System_CentralControl.current.LogPrefs.DLog_Visibility) Debug.LogWarning($"[Visibility] kojo hidden from {c.FirstName} (no actor visible across a room divider): {collect?.message}");
            return false;
        }
        return actlist.Count < 1 || actlist.Contains(c.RefID);
    }

    // validate target baseID

    Character_Trainable _owner = null;
    [JsonIgnore]
    public Character_Trainable Owner
    {
        get
        {
            if (_owner == null && selfRef != -1)
            {
                _owner = scr_System_CampaignManager.current.FindInstanceByID(selfRef);
            }
            return _owner;

        }
    }

    Character_Trainable _target = null;
    [JsonIgnore]
    public Character_Trainable Target
    {
        get
        {
            if (_target == null && targetRef != -1)
            {
                _target = scr_System_CampaignManager.current.FindInstanceByID(targetRef);
            }
            return _target;

        }
        set
        {
            _target = value;
            targetRef = value == null ? -1 : value.RefID;
        }
    }



    [JsonProperty] protected string _eventID = "";
    [JsonIgnore] 
    public string eventID
    {
        get
        {
            return _eventID;
        }
        set
        {
            // a noSex command speaks with its source's kojo through COM.useOwnKojo / kojoSourceID (Character_Personality.GetKOJOMessage_Command)
            if (value == null || value.Length < 1) _eventID = "";
            else _eventID = value;
        }
    }
    public string suffix = "";

    public Memory_Attitude GetActorAttitude(int actorRef)
    {
        if (doerRef == actorRef) return doerAttitude;
        else if (receiverRef == actorRef) return receiverAttitude;
        else return Memory_Attitude.None;
    }
    public int comVariantID = -1;
    [JsonIgnore] public int VariantID { get { return comVariantID; } }


    Character_Relationship _relation = null;
    [JsonIgnore]
    public Character_Relationship Relation
    {
        get
        {
            if (_relation == null && Owner != null && Target != null)
            {
                _relation = Owner.Relationships.FindRelationshipWith(Target);
            }
            return _relation;
        }
    }

    [JsonIgnore]
    public Memory_Response Response
    {
        get
        {
            return response;
        }
    }

    public KojoCollector Copy(string overrideID = null, string overrideSuffix = null)
    {
        var newinstance = new KojoCollector(this.Owner, overrideID != null ? overrideID : this.eventID, overrideSuffix != null ? overrideSuffix : this.suffix);
        newinstance.comVariantID = comVariantID;
        newinstance.selfTags = new List<string>(selfTags);
        newinstance.targetTags = new List<string>(targetTags);
        newinstance.actionTags = new List<string>(actionTags);
        newinstance.rightAlign = rightAlign;
        newinstance.isDoer = isDoer;
        newinstance.selfRef = selfRef;
        newinstance.targetRef = targetRef;
        newinstance.targetNameOverride = targetNameOverride;
        newinstance.doerRef = doerRef;
        newinstance.doerAttitude = doerAttitude;
        newinstance.receiverAttitude = receiverAttitude;
        newinstance.receiverRef = receiverRef;
        newinstance.masterRef = masterRef;
        newinstance.response = response;
        newinstance.refusalContext = refusalContext;
        newinstance.commandID = commandID;
        newinstance.comVariantID = comVariantID;
        newinstance.isRequestAccepted = isRequestAccepted;
        newinstance.hasPackageData = hasPackageData;
        newinstance.hasPermission = hasPermission;
        newinstance.hasCoercedPermission = hasCoercedPermission;
        // First-experience kojo copies its tags before lookup. Keep the same AP-scoped voice.
        if (sourceEP?.Package?.MachinePossession == true) newinstance.sourceEP = sourceEP;
        newinstance.isStrongP = isStrongP;
        newinstance.isPlayerInvolved = isPlayerInvolved;
        newinstance.timestamp = timestamp;
        newinstance.apStatus = apStatus;
        newinstance.isrecording = isrecording;
        return newinstance;
    }

    public void LoadSelfTags(Character_Trainable c, List<string> extraTags)
    {
        selfRef = c.RefID;
        _owner = c;
        if (extraTags != null) this.selfTags.AddRange(extraTags);
        UtilityEX.GetActorTag(ref this.selfTags, c);
    }

    [JsonIgnore] public List<string> SelfTags { get { return selfTags; } }
    [JsonProperty] protected List<string> selfTags = new List<string>();
    [JsonIgnore] public List<string> TargetTags { get { return targetTags; } }
    [JsonProperty] protected List<string> targetTags = new List<string>();
    /// <summary>
    /// Owner's action tags from the loaded EP (EvaluationPackage.GetActorEPTags: COM tags + EP extra tags, eg. sex, kiss).
    /// Portrait only - added to the kojo's self portrait tags, never used for kojo requirement matching.
    /// </summary>
    [JsonIgnore] public List<string> ActionTags { get { return actionTags; } }
    [JsonProperty] protected List<string> actionTags = new List<string>();

    public bool requireAnimate = true;

    /// <summary>
    /// Runtime only: experience log of the message collector this kojo is fetched for. Kojo Results register
    /// their changes here (e.g. modifyRelationship) so they print in the same flush as the kojo.
    /// </summary>
    [JsonIgnore] public ExperienceLog expLog = null;

    public bool rightAlign = false;
    public bool isDoer = true;
    public bool isPlayerInvolved = false;

    public MessageCollect_KojoEntry collect = null;


    // first, will need to get self and target character instance
    public int selfRef = -1;
    public int targetRef = -1;
    [JsonIgnore] public string targetNameOverride;
    public int doerRef = -1;
    public Memory_Attitude doerAttitude = Memory_Attitude.None;
    public int receiverRef = -1;
    public Memory_Attitude receiverAttitude = Memory_Attitude.None;
    public int masterRef = -1;
    public Memory_Response response = Memory_Response.Accept;
    [JsonIgnore] public ResponseEntry.RefusalContext refusalContext;

    public string commandID = "";

    COM _targetCOM = null;
    [JsonIgnore]
    public COM targetCOM { get
        {
            if (_targetCOM == null && commandID != "")
            {
                _targetCOM = scr_System_Serializer.current.MasterList.COMs.GetByID(commandID);
            }
            return _targetCOM;
        } }


    // if relationship exist -> it will always exist
    // 

    // validate ep

    /*
    - success?
    - attitude
    - permission
    */
    public bool isRequestAccepted = true;
    public bool hasPermission = true;
    public bool IsForced = false;
    public bool hasPackageData = false;
    public bool isStrongP = false;
    public AP_Status apStatus = AP_Status.none;
    public KojoCollector() { }
    public KojoCollector(Character_Trainable c, string eventID, string suffix = "", VisibilityLevel visibility = VisibilityLevel.Roomwide)
    {
        this.eventID = eventID;
        selfRef = c.RefID;
        this.suffix = suffix;
        this.Visibility = visibility;
        this.timestamp = scr_System_Time.current.getCurrentTime();
    }

    public void LoadRel(Character_Relationship rel)
    {
        if (rel == null)
        {
            Debug.LogError("error loadrel null");
            return;
        }else if (this.Owner != null && this.Owner != rel.Owner && this.Owner.SocialIdentity != rel.Owner)
        {
            Debug.LogError("ERROR LOADREL WRONG REL OWNER");
            return;
        }
        this.Target = rel.Target;
        this.isPlayerInvolved = this.isPlayerInvolved 
            || (Owner.CurrentJob != null && Owner.CurrentJob.actorRefID.Contains(0)) 
            || (Target.CurrentJob != null && Target.CurrentJob.actorRefID.Contains(0));

        UtilityEX.GetActorTag(ref this.selfTags, Owner);

        UtilityEX.GetActorTag(ref this.targetTags, Target);
    }

    EvaluationPackage sourceEP;

    // The body stays the collector's owner for role tests, descriptions and portraits.
    // A machine without a speaking personality leaves the event's narration alone.
    internal Character_Personality ActionVoice(Character_Personality ordinary)
    {
        if (sourceEP?.Package?.MachinePossession == true && selfRef == sourceEP.DoerRef)
            return sourceEP.Package.MachineVoice;
        return ordinary;
    }

    public bool UseEPPartnerAsTarget()
    {
        if (!hasPackageData || (selfRef != doerRef && selfRef != receiverRef)) return false;
        int partnerRef = selfRef == doerRef ? (receiverRef >= 0 ? receiverRef : doerRef) : doerRef;
        if (partnerRef < 0) return false;
        if (targetRef == partnerRef) return true;
        var partner = scr_System_CampaignManager.current.FindInstanceByID(partnerRef);
        if (partner == null) return false;
        Target = partner;
        _relation = null;
        // Never retain the injected listener's tags or mutate an EP's shared tag list.
        targetTags = sourceEP != null
            ? new List<string>(partner == sourceEP.Doer ? sourceEP.DoerTargetTag : sourceEP.ReceiverTargetTag)
            : new List<string>();
        UtilityEX.GetActorTag(ref targetTags, partner);
        return true;
    }
    /// <summary>
    /// Load EP data.
    /// </summary>
    /// <param name="loadReceiver">if True, load receiver's relationship</param>
    public void LoadEPRecord(EvaluationPackageRecord ep, ActorRecord target)
    {
        if (ep == null) return;
        hasPackageData = true;
        hasPermission = ep.hasPermission;
        var effMasterRec = ep.Master ?? ep.Doer;
        bool ownerIsMasterRec = effMasterRec != null && effMasterRec.Match(Owner);
        if (ownerIsMasterRec) hasCoercedPermission = false;
        else if (ep.Doer != null && ep.Doer.Match(Owner)) hasCoercedPermission = ep.doerHasCoercedPermission;
        else if (ep.Receiver != null && ep.Receiver.Match(Owner)) hasCoercedPermission = ep.receiverHasCoercedPermission;
        else hasCoercedPermission = false;
        isStrongP = ep.isStrongP;

        var targetCandidate = Owner.Relationships.FindRelationshipWith(target.baseID);
        var masterCandidate = ep.Master != null ? Owner.Relationships.FindRelationshipWith(ep.Master.baseID)
                                                : ep.Doer != null ? Owner.Relationships.FindRelationshipWith(ep.Doer.baseID)
                                                : null;

        if (ep.Doer != null && ep.Doer.Match(Owner))
        {
            if (ep.Receiver == null) this.selfTags = ep.DoerTargetTag;
            else this.selfTags = ep.DoerSelfTag;

            UtilityEX.GetActorTag(ref this.selfTags, Owner);
            this.actionTags = new List<string>(ep.DoerTargetTag);
            // portrait role (global portrait role blocks require doer/receiver); solo acts have no role
            if (ep.Receiver != null && !ep.Receiver.Match(Owner)) this.actionTags.Add("doer");
            UtilityEX.AddPortraitDisplayTags(this.actionTags);
        }
        else if (ep.Receiver != null && ep.Receiver.Match(Owner))
        {
            this.selfTags = ep.ReceiverSelfTag;

            UtilityEX.GetActorTag(ref this.selfTags, Owner);
            this.actionTags = new List<string>(ep.ReceiverTargetTag);
            this.actionTags.Add("receiver");
            UtilityEX.AddPortraitDisplayTags(this.actionTags);
        }

        if (ep.Receiver != null)
        {
            if (ep.Receiver.Equal(target))
            {
                targetTags = ep.ReceiverTargetTag;
                if (targetCandidate != null)
                {
                    Target = targetCandidate.Target;
                    receiverRef = targetCandidate.Target.RefID;
                }
            }
            receiverAttitude = ep.ReceiverAttitude;
        }
        if (ep.Doer != null)
        {
            if (ep.Doer.Equal(target))
            {
                targetTags = ep.DoerTargetTag;
                if (targetCandidate != null)
                {
                    doerRef = targetCandidate.Target.RefID;
                    Target = targetCandidate.Target;
                }
            }
            doerAttitude = ep.DoerAttitude;
        }

        if (masterCandidate != null) masterRef = masterCandidate.Target.RefID;

        if (ep.comVariantID != -1)
        {
            this.commandID = ep.commandID;
            this.comVariantID = ep.comVariantID;
        }

        // COM portrait-only pose keywords, only when Owner is this EP's doer/receiver (actionTags filled above)
        if (this.actionTags.Count > 0 && ep.commandID != "")
        {
            var com = scr_System_Serializer.current.MasterList.COMs.GetByID(ep.commandID);
            string role = this.actionTags.Contains("receiver") ? "receiver" : this.actionTags.Contains("doer") ? "doer" : "";
            if (com != null) com.AddPortraitTags(this.actionTags, role);
            Utility.DistinctInPlace(this.actionTags);
        }

        if (Target == null && targetCandidate != null)
        {
            Target = targetCandidate.Target;
        }

        IsForced = ep.isForced;

        isPlayerInvolved = isPlayerInvolved || ep.isPlayerInvolved;
        isRequestAccepted = ep.requestAccepted;
        response = ep.Response;
    }

    /// <summary>
    /// Load EP data.
    /// </summary>
    /// <param name="loadReceiver">if True, load receiver's relationship</param>
    public void LoadEP(EvaluationPackage ep, Character_Trainable target)
    {
        if (ep == null) return;
        sourceEP = ep;
        hasPackageData = true;
        hasPermission = ep.hasPermission;
        hasCoercedPermission = ep.HasCoercedPermissionFor(Owner);
        isStrongP = ep.isStrongP;
        if (ep.Package != null) this.apStatus = ep.Package.internalState;
        if (ep.Doer == Owner)
        {
            if (ep.Receiver == null) this.selfTags = ep.DoerTargetTag;
            else this.selfTags = ep.DoerSelfTag;

            UtilityEX.GetActorTag(ref this.selfTags, ep.Doer);
        }
        else if (ep.Receiver == Owner)
        {
            this.selfTags = ep.ReceiverSelfTag;

            UtilityEX.GetActorTag(ref this.selfTags, ep.Receiver);
        }

        if (ep.Receiver != null)
        {
            receiverRef = ep.Receiver.RefID;
            if (target == ep.Receiver)
            {
                Target = ep.Receiver;
                targetTags = ep.ReceiverTargetTag;
                UtilityEX.GetActorTag(ref this.targetTags, ep.Receiver);
            }
            receiverAttitude = ep.ReceiverAttitude;
        }
        if (ep.Doer != null)
        {
            doerRef = ep.Doer.RefID;
            if (target == ep.Doer)
            {
                Target = ep.Doer;
                targetTags = ep.DoerTargetTag;
                UtilityEX.GetActorTag(ref this.targetTags, ep.Doer);
            }
            doerAttitude = ep.DoerAttitude;
        }

        // portrait only - empty when Owner is not this EP's doer/receiver (live action tags are used instead)
        this.actionTags = UtilityEX.GetEPPortraitActionTags(ep, Owner);

        if (ep.Master != null) masterRef = ep.Master.RefID;
        else if (ep.Doer != null) masterRef = ep.Doer.RefID;

        if (ep.targetCOM != null)
        {
            this.commandID = ep.targetCOM.ID;
            this.comVariantID = ep.VariantID;

            //ep.targetCOM.AddPortraitTags(this.actionTags, Owner == ep.Doer ? "doer" : Owner == ep.Receiver ? "receiver" : "");
        }

        Utility.DistinctInPlace(actionTags);

        if (Target == null && target != null)
        {
            Target = target;
        }

        IsForced = ep.isForced;

        // first experience happening in this interaction (firstexp_[class] / firstexp_partner_[class]) - added to a copy,
        // selfTags above is the EP's own cached tag list
        var firstExpTags = ep.GetFirstExperienceTags(Owner);
        if (firstExpTags.Count > 0)
        {
            this.selfTags = new List<string>(this.selfTags);
            this.selfTags.AddRange(firstExpTags);
        }

        if (ep.Package is ActionPackage_Talk talkAP)
        {
            this.kojoFallbackKeys = talkAP.GetKojoFallbackKeys(this.eventID);
            if (talkAP.TopicOwnerRef >= 0 && Owner != null)
            {
                this.selfTags = new List<string>(this.selfTags);
                this.selfTags.Add(Owner.RefID == talkAP.TopicOwnerRef ? "topic_owner" : "topic_listener");
            }
        }

        isPlayerInvolved = isPlayerInvolved || ep.Package.actorRefs.Contains(scr_System_CampaignManager.current.Player.RefID);
        isRequestAccepted = ep.requestAccepted;
        response = ep.Response;
    }

    public bool RightAlign(Character_Trainable c)
    {
        return rightAlign || !DirectlyRelated(c);
    }

    public DateTime timestamp = DateTime.MinValue;
    [JsonIgnore] public DateTime Timestamp { get { return timestamp; } }

    [JsonIgnore]
    public AP_Status APStatus
    {
        get
        {
            return this.apStatus;
        }
    }

    public void ReplaceString(string oldstring, string newstring)
    {
        if (collect != null)
        {
            collect.ReplaceString(oldstring, newstring);
        }
    }

    public void RecordActor(Dictionary<int, ActorRecord> recTable)
    {
        foreach (var actorref in relevantActorRefs) RecordActorSingle(actorref, recTable);
        RecordActorSingle(selfRef, recTable, true);
        if (targetRef != selfRef) RecordActorSingle(targetRef, recTable, true);
        if (doerRef != targetRef && doerRef != selfRef) RecordActorSingle(doerRef, recTable, true);
        if (receiverRef != doerRef && receiverRef != targetRef && receiverRef != selfRef) RecordActorSingle(receiverRef, recTable, true);
    }

    public void CollectPortraitRefs(HashSet<int> refs, bool requireOverride)
    {
        if (collect != null) collect.CollectPortraitRefs(refs, requireOverride);
    }

    /// <summary>See MessageCollect.CollectPortraitTags.</summary>
    public void CollectPortraitTags(Dictionary<int, List<string>> selfTags, Dictionary<int, List<string>> targetTags)
    {
        if (collect != null) collect.CollectPortraitTags(selfTags, targetTags);
    }

    public void ReadActorRecord(Dictionary<string, ActorRecord> recTable)
    {
        //foreach (var actorref in relevantActorRefs) LoadActorSingle(actorref, recTable);
        //if (!relevantActorRefs.Contains(selfRef)) LoadActorSingle(selfRef, recTable);
        //if (!relevantActorRefs.Contains(targetRef)) LoadActorSingle(targetRef, recTable);
        //if (!relevantActorRefs.Contains(doerRef)) LoadActorSingle(doerRef, recTable);
        //if (!relevantActorRefs.Contains(receiverRef)) LoadActorSingle(receiverRef, recTable);

        relevantActorRefsOverride = new List<int>();
        foreach (var actorref in relevantActorRefs)
        {
            bool remapped = false;
            foreach (var rec in recTable)
            {
                if (rec.Value.refID == -1) continue;
                if (rec.Value.refID == actorref && rec.Value.refID_overwrite != -1)
                {
                    relevantActorRefsOverride.Add(rec.Value.refID_overwrite);
                    remapped = true;
                    break;
                }
            }
            if (!remapped) relevantActorRefsOverride.Add(actorref);
        }

        collect.ReadActorRecord(recTable);
    }

    void RecordActorSingle(int refID, Dictionary<int, ActorRecord> recTable, bool incCount = false)
    {
        if (refID == -1) return;
        var actor = scr_System_CampaignManager.current.FindInstanceByID(refID);
        if (actor == null) return;
        foreach(var rec in recTable)
        {
            if (rec.Key == refID)
            {
                if (incCount) rec.Value.Count += 1;
                return;
            }
        }
        var newrec = new ActorRecord(actor);
        if (incCount) newrec.Count += 1;
        recTable.Add(actor.RefID, newrec);
        Debug.Log($"adding element to recTable {newrec.Name}");
    }
}

