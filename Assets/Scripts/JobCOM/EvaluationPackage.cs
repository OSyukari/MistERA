using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public enum ParticipantType { 
    doer,
    receiver,
    master,
    observer
}

public enum EPPermissionState
{
    None,
    Coerced,
    Granted
}

public interface I_ResultStorage
{
    public bool requestAccepted { get; }
    public bool HasPermission { get; }
    public bool HasCoercedPermission { get; }
    public bool isForced { get; }
    public Memory_Response Response { get; }
    public Memory_Attitude GetActorAttitude(int refid);
    public int VariantID { get; }
    public AP_Status APStatus { get; }
    public bool isRecording { get; }
}

public partial class EvaluationPackage : I_ResultStorage
{
    [JsonIgnore] public bool isRecording { get { return false; } }
    [JsonIgnore]
    public bool requestAccepted
    {
        get
        {
            return this.Package.requestAccepted;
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
    [JsonIgnore]
    public bool HasCoercedPermission
    {
        get
        {
            return this.hasCoercedPermission;
        }
    }
    [JsonIgnore] public bool DoerHasCoercedPermission => doerHasCoercedPermission;
    [JsonIgnore] public bool ReceiverHasCoercedPermission => receiverHasCoercedPermission;
    [JsonIgnore] public Character_Trainable EffectiveMaster => Master ?? Doer;

    /// <summary>
    /// Speaker-scoped coerced permission flag: the effective master (Master ?? Doer) is never coerced;
    /// non-master Doer uses doerHasCoercedPermission; non-master Receiver uses receiverHasCoercedPermission.
    /// </summary>
    public bool HasCoercedPermissionFor(Character_Trainable speaker)
    {
        if (speaker == null) return hasCoercedPermission;
        var effMaster = EffectiveMaster;
        if (effMaster != null && speaker == effMaster) return false;
        if (speaker == Doer) return doerHasCoercedPermission;
        if (speaker == Receiver) return receiverHasCoercedPermission;
        return false;
    }

    static bool IsIntimidatedAfraidOf(Character_Trainable self, Character_Trainable pressureSource)
    {
        if (self == null || pressureSource == null || self == pressureSource || self.Relationships == null) return false;
        if (!self.Relationships.HasIntimidatedPressure(pressureSource)) return false;
        string attID = self.Relationships.GetCurrentAttitude()?.ID;
        return attID == "character_attitude_afraid" || attID == "character_attitude_terrified";
    }

    public static EPPermissionState ResolvePermissionState(I_ResultStorage ep, Character_Trainable self, Character_Trainable target)
    {
        if (ep == null) return EPPermissionState.None;

        Character_Trainable effMaster = null;
        if (ep is EvaluationPackage rawEp) effMaster = rawEp.EffectiveMaster;
        else if (ep is KojoCollector kol) effMaster = kol.ResolveEffectiveMaster();

        bool selfIsMaster = self != null && effMaster != null && self == effMaster;
        if (selfIsMaster)
            return ep.HasPermission ? EPPermissionState.Granted : EPPermissionState.None;

        bool speakerCoerced = ep is EvaluationPackage evalPkg && self != null
            ? evalPkg.HasCoercedPermissionFor(self)
            : ep.HasCoercedPermission;
        if (speakerCoerced) return EPPermissionState.Coerced;

        if (self != null && (IsIntimidatedAfraidOf(self, target) || IsIntimidatedAfraidOf(self, effMaster)))
            return EPPermissionState.Coerced;

        if (!ep.HasPermission) return EPPermissionState.None;
        if (ep.isForced) return EPPermissionState.Coerced;
        return EPPermissionState.Granted;
    }
    [JsonIgnore]
    public bool isForced
    {
        get
        {
            return this.Package.isForced;
        }
    }


    protected bool initializedRand = false;
    protected Unity.Mathematics.Random Random;
    /// <summary>
    /// 
    /// </summary>
    /// <param name="count"></param>
    /// <param name="maxVal">exclude maxval</param>
    /// <param name="minVal"></param>
    /// <returns></returns>
    protected int Dice(int count, int maxVal, int minVal)
    {
        if (!initializedRand)
        {
            Random = new Unity.Mathematics.Random((uint)GetHashCode());
            initializedRand = true;
        }
        int counter = 0;
        for (int i = 0; i < count; i++)
        {
            counter += Random.NextInt(minVal, maxVal);
        }
        return counter;
    }

    [JsonProperty] private int doerRef = -1;
    private Character_Trainable doerCache = null;
    [JsonIgnore] public Character_Trainable Doer { get { 
            if (doerCache == null && doerRef > -1) doerCache = scr_System_CampaignManager.current.FindInstanceByID(doerRef);
            return doerCache;
        } }

    [JsonIgnore]
    public bool isPlayerEP { get
        {
            return receiverRef == 0 || doerRef == 0;
        } }

    [JsonProperty] private int receiverRef = -1;
    private Character_Trainable receiverCache = null;

    [JsonIgnore] public Character_Trainable Receiver
    {
        get
        {
            if (receiverCache == null && receiverRef > -1) receiverCache = scr_System_CampaignManager.current.FindInstanceByID(receiverRef);
            return receiverCache;
        }
    }

    public Character_Relationship Relationship(Character_Trainable self)
    {
        if (self == null) return null;
        else if (this.Doer == self) return this.Doer.Relationships.FindRelationshipWith(this.Receiver);
        else if (this.Receiver == self) return this.Receiver.Relationships.FindRelationshipWith(this.Doer);
        else return null;
        
    }

    private List<Character_Trainable> additionalActorsCache = null;
    private List<Character_Trainable> additionalActors{get
        {
            if (additionalActorRefs == null) return new List<Character_Trainable>();
            if (additionalActorsCache == null)
            {
                additionalActorsCache = new List<Character_Trainable>();
                foreach(var i in additionalActorRefs) additionalActorsCache.Add(scr_System_CampaignManager.current.FindInstanceByID(i));
            }
            return additionalActorsCache;
        }
    }
    [JsonProperty] private List<int> additionalActorRefs = new List<int>();

    [JsonIgnore] public Character_Trainable Master { get { return (Package != null ?  Package.Master : null); } }

    [JsonIgnore]
     public AP_Priority EP_Priority
    {
        get
        {
            bool isplayerPacakge = this.Actors.Find(x => x.RefID == 0) != null;
            bool isInteraction = this.ReceiverTargetTag.Contains("interaction") && !this.ReceiverTargetTag.Contains("NonInteraction");
            bool isSpecial = this.ReceiverTargetTag.Contains("initSex") || this.ReceiverTargetTag.Contains("endSex");

            if (isplayerPacakge)
            {
                if (isSpecial) return AP_Priority.player_interaction_special;
                else return AP_Priority.player_interaction;
            }
            else
            {
                if (isSpecial) return AP_Priority.npc_interaction_special;
                else if (isInteraction) return AP_Priority.npc_interaction;
                else return AP_Priority.npc_action;
            }
        }
    }

    public override string ToString()
    {
        var sb = new System.Text.StringBuilder(); // preallocate capacity

        sb.Append('[')
          .Append(this.Package == null ? "?" : this.Package.Duration)
          .Append("]")
          .Append(this.Doer == null ? "null" : this.Doer.FirstName)
          .Append('|')
          .Append(this.targetCOM == null ? "notCOM" : this.targetCOM.DisplayName(this.VariantID))
          .Append('|')
          .Append(this.Receiver == null ? "null": this.Receiver.FirstName);

        return sb.ToString();
    }

    protected List<int> actorRefs = null;
    [JsonIgnore]
    public List<int> ActorRefs
    {
        get
        {
            if (actorRefs == null)
            {
                actorRefs = new List<int>();

                actorRefs.Add(DoerRef);
                actorRefs.Add(ReceiverRef);
                actorRefs.AddRange(additionalActorRefs);
                Utility.DistinctInPlace(actorRefs);
                actorRefs.Remove(-1);
            }
            return actorRefs;
        }
    }

    protected List<Character_Trainable> actors = null;
    [JsonIgnore] public List<Character_Trainable> Actors { get { 
            if (actors == null)
            {
                actors = new List<Character_Trainable>();

                if (Doer != null) actors.Add(Doer);
                if (Receiver != null) actors.Add(Receiver);

                if (additionalActors != null)
                {
                    actors.AddRange(additionalActors);
                }

                Utility.DistinctInPlace(actors);
                actors.Remove(null);
            }
            return actors; } }

    [JsonProperty] protected int requestRate, requestBonus, attitudeRate_pos_doer, attitudeRate_neg_doer;
    [JsonProperty] protected int responseRate, responseBonus, attitudeRate_pos_receiver, attitudeRate_neg_receiver;

    [JsonIgnore] public int ResponseRate { get { return responseRate; } }
    [JsonIgnore] public int RequestRate { get { return requestRate; } }
    /// <summary>Chance (%) the attitude roll lands on Dislike (RollAttitude) - read-only, for previews.</summary>
    [JsonIgnore] public int AttitudeRateNegDoer { get { return attitudeRate_neg_doer; } }
    [JsonIgnore] public int AttitudeRateNegReceiver { get { return attitudeRate_neg_receiver; } }

    [JsonIgnore] public int EffectiveRequestRate
    {
        get
        {
            if (p?.MachineControlledDoer == true) return 100;
            // a player doer is never refused on their behalf, so AP aggregation / UI gates (e.g. joining an NPC's
            // treatReceiverAsDoer activity) must not evaluate the player's own AI willingness
            if (Doer != null && Doer.RefID == 0) return 100;
            if (forcedResponse_doer >= Memory_Response.Accept) return 100;
            if (forcedResponse_doer != Memory_Response.None) return 0;
            return requestRate;
        }
    }
    [JsonIgnore] public int EffectiveResponseRate
    {
        get
        {
            // a player receiver is never refused on their behalf (RollResponse), so AP aggregation / UI gates must not
            // disable the command on the player's own willingness (or a personality-forced refusal)
            if (Receiver != null && Receiver.RefID == 0) return 100;
            if (forcedResponse_receiver >= Memory_Response.Accept) return 100;
            if (forcedResponse_receiver != Memory_Response.None) return 0;
            return responseRate;
        }
    }

    public List<string> GetActorEPTags(int refID)
    {
        if (this.DoerRef == refID) return this.DoerTargetTag;
        else if (this.ReceiverRef == refID) return this.ReceiverTargetTag;
        else return new List<string>();
    }

    public List<string> GetActorEPSelfTags(int refID)
    {
        if (this.DoerRef == refID) return this.DoerSelfTag;
        else if (this.ReceiverRef == refID) return this.ReceiverSelfTag;
        else return new List<string>();
    }

    /// <summary>
    /// Tags describing the OTHER participant in this EP relative to refID (i.e. what refID's interaction partner is doing/experiencing).
    /// Mirrors GetActorEPTags but resolves to the counterpart role instead of refID's own role.
    /// </summary>
    public List<string> GetActorEPTargetTags(int refID)
    {
        if (this.DoerRef == refID) return this.ReceiverTargetTag;
        else if (this.ReceiverRef == refID) return this.DoerTargetTag;
        else return new List<string>();
    }
    [JsonIgnore]
    public Memory_Attitude ReceiverAttitude
    {
        get { return attitude_receiver; }
        set { attitude_receiver = value; }
    }

    [JsonIgnore]
    public Memory_Attitude DoerAttitude
    {
        get{ return attitude_doer; }
        set { attitude_doer = value; }
    }

    List<string> extraDoerTags = new List<string>();
    List<string> extraCOMTags = new List<string>();
    List<string> extraReceiverTags = new List<string>();
    [JsonProperty] List<string> injectedDoerTags = new List<string>();
    [JsonProperty] List<string> injectedCOMTags = new List<string>();
    [JsonProperty] List<string> injectedReceiverTags = new List<string>();

    [JsonIgnore] internal ulong TagCacheRevision { get; private set; }

    // Validation must not materialize a tag list (including the empty nonparticipant result).
    internal List<string> GetCachedActorEPTags(int refID, bool partner)
    {
        if (DoerRef == refID) return partner ? _receiverTargetTag : _doerTargetTag;
        if (ReceiverRef == refID) return partner ? _doerTargetTag : _receiverTargetTag;
        return null;
    }

    /// <summary>
    /// Must be called whenever extraDoerTags/extraCOMTags/extraReceiverTags/injectedDoerTags/injectedCOMTags/injectedReceiverTags change,
    /// so DoerSelfTag/ReceiverTargetTag/DoerTargetTag/ReceiverSelfTag recompute instead of returning stale cached data.
    /// Returned lists are mutable, so job caches also compare their exact contents rather than relying on this revision alone.
    /// </summary>
    private void InvalidateTagCache()
    {
        unchecked { TagCacheRevision++; }
        _doerSelfTag = null;
        _receiverTargetTag = null;
        _doerTargetTag = null;
        _receiverSelfTag = null;
        // the permission context is built from these tags; Evaluate runs this before its willingness checks
        ClearPermissionContextCache();
    }

    List<string> _doerSelfTag = null;

    [JsonIgnore] public List<string> DoerSelfTag { get
        {
            if (_doerSelfTag == null)
            {
                if (this.receiverRef == -1 || receiverRef == doerRef) _doerSelfTag = DoerTargetTag;
                else _doerSelfTag = extraDoerTags.Concat(injectedDoerTags).Distinct().ToList();
            }
            return _doerSelfTag;
        } }

    List<string> _receiverTargetTag = null;
    [JsonIgnore] public List<string> ReceiverTargetTag
    {
        get
        {
            if (_receiverTargetTag == null)
            {
                _receiverTargetTag = Enumerable.Concat(targetCOM == null? new List<string>() : targetCOM.comTags, extraCOMTags).Concat(extraReceiverTags).Concat(injectedReceiverTags).Concat(injectedCOMTags).Distinct().ToList();
            }
            return _receiverTargetTag;
        }
    }

    List<string> _doerTargetTag = null;
    [JsonIgnore] public List<string> DoerTargetTag
    {
        get
        {
            if (_doerTargetTag == null)
            {
                HashSet<string> tagSet = new();

                if (targetCOM != null)
                {
                    foreach (var tag in targetCOM.comTags) tagSet.Add(tag);
                }

                foreach (var tag in extraCOMTags) tagSet.Add(tag);
                foreach (var tag in extraDoerTags) tagSet.Add(tag);
                foreach (var tag in injectedDoerTags) tagSet.Add(tag);
                foreach (var tag in injectedCOMTags) tagSet.Add(tag);

                _doerTargetTag = new List<string>(tagSet);
            }
            return _doerTargetTag;
        }
    }

    [JsonIgnore]
    public List<string> ExtraCOMTags
    {
        get
        {
            HashSet<string> tagSet = new();
            foreach (var tag in extraCOMTags) tagSet.Add(tag);
            foreach (var tag in injectedCOMTags) tagSet.Add(tag);
            return new List<string>(tagSet);
        }
    }

    List<string> _receiverSelfTag = null;
    [JsonIgnore] public List<string> ReceiverSelfTag { get
        {
            if (_receiverSelfTag == null)
            {
                _receiverSelfTag = extraReceiverTags.Concat(injectedReceiverTags).Distinct().ToList();
            }
            return _receiverSelfTag;
        } }

    //MessageLog log;

    [JsonIgnore] public COM targetCOM { get { return Package == null ? null : Package.targetCOM; } }
    //bool isValid;

    [JsonIgnore] public Job job { get { return p.job; } }
    Job_Sex_Group jobSex { get { return job as Job_Sex_Group; } }
    ActionPackage p;
    ActionPackage_Sex pSex { get { return p as ActionPackage_Sex; } }

    [JsonIgnore] public int DoerRef { get { return doerRef; } }
    [JsonIgnore] public int ReceiverRef { get { return receiverRef; } }
    [JsonIgnore] public ActionPackage Package { get { return p; } }

    /// <summary>Move an accepted evaluation out of a stopped demand AP without rerolling it.</summary>
    internal void TransferAcceptedDemand(ActionPackage source, ActionPackage continuation)
    {
        if (p != source || continuation == null || !source.requestAccepted)
            throw new InvalidOperationException("Invalid accepted demand continuation");
        p = continuation;
    }

    [JsonIgnore]
    public bool isStrongP
    {
        get
        {
            var pp = this.Package as ActionPackage_Sex;
            // an upgrade command (French kiss...) is its parent's strong round
            return pp == null ? false : pp.isStrongPenetration || (pp.targetCOM != null && pp.targetCOM.IsUpgrade);
        }
    }

    /// <summary> This round runs strong: a re-issued force ("tongue") variant, or a force variant itself (Fuck_2's isForce). </summary>
    [JsonIgnore]
    bool IsStrongAct
    {
        get
        {
            var pp = pSex;
            if (pp == null || pp.targetCOM == null) return false;
            return pp.isStrongPenetration || (pp.COMVariantID >= 0 && pp.COMVariantID < pp.targetCOM.variants.Count && pp.targetCOM.variants[pp.COMVariantID].setForce);
        }
    }

    public Memory_Attitude GetActorAttitude(int actorRef)
    {
        if (Doer != null && Doer.RefID == actorRef) return DoerAttitude;
        else if (Receiver != null && Receiver.RefID == actorRef) return ReceiverAttitude;
        else return Memory_Attitude.None;
    }
    [JsonIgnore] public int VariantID { get { return Package.COMVariantID; } }

    public EvaluationPackage()
    {

    }
    public EvaluationPackage( Character_Trainable doer, Character_Trainable receiver, COM targetCOM, ActionPackage p, List<Character_Trainable> extraActors = null)
    {
        //isValid = true;

        if (doer != null)
        {
            this.doerRef = doer.RefID;
            this.doerCache = doer;
        }
        //else isValid = false;

        if (receiver != null)
        {
            this.receiverCache = receiver;
            this.receiverRef = receiver.RefID;
        }
        //this.job = p.job;
        this.p = p;

       

        if (extraActors != null)
        {
            foreach(var i in extraActors) additionalActorRefs.Add(i.RefID);
            this.additionalActorsCache = extraActors;
        }
        //result_experiences = new Dictionary<int, Dictionary<string, int>>();
    }

    public bool isDoer(Character_Trainable c) { return Doer == c; }
    public bool isReceiver(Character_Trainable c) { return Receiver == c; }

    // Validation Codes

    public void AddExtraCOMTags(string s)
    {
        this.injectedCOMTags.Add(s);
        Utility.DistinctInPlace(this.injectedCOMTags);
        InvalidateTagCache();
    }
    public void AddExtraActorTags(string doer, string receiver)
    {
        if (doer != "") this.injectedDoerTags.Add(doer);
        if (receiver != "") this.injectedReceiverTags.Add(receiver);
        InvalidateTagCache();
    }

    public bool Evaluate(bool reset = false)
    {
        this.tooltip.Clear();
        if (reset)
        {
            this.doerCache = null;
            this.receiverCache = null;
        }

        this.modifiers.Reset(null, reset);
        ResetPermissionResults();
        extraDoerTags = new List<string>();
        extraCOMTags = new List<string>();
        extraReceiverTags = new List<string>();

        UtilityEX.GetInteractionTagsFrom(Doer, Receiver, targetCOM, VariantID, ref extraDoerTags, ref extraCOMTags, ref extraReceiverTags);
        UtilityEX.GetJobInteractionTagsFrom(Doer, Receiver, targetCOM, this.job, ref extraDoerTags, ref extraCOMTags, ref extraReceiverTags);
        ApplyPackageInjectedTags();
        InvalidateTagCache();
        doerHasPermission = true;
        receiverHasPermission = true;
        hasPermission = true;
        doerHasCoercedPermission = false;
        receiverHasCoercedPermission = false;
        hasCoercedPermission = false;
        CalculateRequestRate();
        CalculateResponseRate();
        ApplyForcedPermissionRapeTags();

        return true;
    }



    public bool hasPermission = true;
    bool doerHasPermission = true;
    bool receiverHasPermission = true;
    public bool hasCoercedPermission = false;
    bool doerHasCoercedPermission = false;
    bool receiverHasCoercedPermission = false;
    public int RecentRefusalPenalty = 0;

    void ApplyPackageInjectedTags()
    {
        if (p == null) return;
        static void Merge(List<string> src, List<string> dst)
        {
            if (src == null) return;
            for (int i = 0; i < src.Count; i++)
            {
                var tag = src[i];
                if (!string.IsNullOrEmpty(tag) && !dst.Contains(tag)) dst.Add(tag);
            }
        }
        Merge(p.EventInjectedDoerTags, extraDoerTags);
        Merge(p.EventInjectedReceiverTags, extraReceiverTags);
        Merge(p.EventInjectedCOMTags, extraCOMTags);
        if (p.CorruptedDuelActorRefs != null)
        {
            if (Doer != null && p.CorruptedDuelActorRefs.Contains(Doer.RefID) && !extraDoerTags.Contains("corrupted"))
                extraDoerTags.Add("corrupted");
            if (Receiver != null && p.CorruptedDuelActorRefs.Contains(Receiver.RefID) && !extraReceiverTags.Contains("corrupted"))
                extraReceiverTags.Add("corrupted");
        }
    }

    bool IsAlteredMindstate(Character_Trainable actor, bool isDoer)
    {
        if (actor?.Stats == null) return false;
        if (actor.Stats.isConsciousnessUnconscious || actor.isTimeStopped) return true;
        static bool HasAltered(List<string> tags) => tags != null
            && (tags.Contains("hypnotised") || tags.Contains("timestop") || tags.Contains("unconscious"));
        if (targetCOM != null && HasAltered(targetCOM.comTags)) return true;
        if (HasAltered(extraCOMTags) || HasAltered(injectedCOMTags)) return true;
        return isDoer
            ? HasAltered(extraDoerTags) || HasAltered(injectedDoerTags)
            : HasAltered(extraReceiverTags) || HasAltered(injectedReceiverTags);
    }

    // Event-forced sex (ForceAccept without SkipPermissions): if a conscious, un-hypnotized
    // participant lacks required permission, tag the act as rape so fear, pride, memory and
    // nonconsent first-experience hooks fire without changing the forced acceptance itself.
    void ApplyForcedPermissionRapeTags()
    {
        if (p == null || !p.ForceAccept || p.SkipPermissions || hasPermission) return;
        if (targetCOM == null || !(p is ActionPackage_Sex || targetCOM.comTags.Contains("sex")) || Doer == null || Receiver == null || Doer == Receiver) return;

        bool changed = false;
        if (!receiverHasPermission && !IsAlteredMindstate(Receiver, false))
        {
            if (!extraReceiverTags.Contains("raped")) extraReceiverTags.Add("raped");
            if (!extraDoerTags.Contains("rapist")) extraDoerTags.Add("rapist");
            if (!extraCOMTags.Contains("rape")) extraCOMTags.Add("rape");
            changed = true;
        }
        if (!doerHasPermission && !IsAlteredMindstate(Doer, true))
        {
            if (!extraDoerTags.Contains("raped")) extraDoerTags.Add("raped");
            if (!extraReceiverTags.Contains("rapist")) extraReceiverTags.Add("rapist");
            if (!extraCOMTags.Contains("rape")) extraCOMTags.Add("rape");
            changed = true;
        }
        if (changed) InvalidateTagCache();
    }

    // Orifice body tag -> derived acceptance stat set by the penetrated side's current stimulation level.
    static readonly (string bodyTag, string statID)[] PenetrationAcceptanceStats =
    {
        ("vagina", "v_acceptance"), ("anus", "a_acceptance"), ("mouth", "o_acceptance")
    };

    /// <summary>
    /// For "penetration" commands, the orifice tag in the command's own body requirements names the penetrated side
    /// and its acceptance stat - no body part selection needed. Returns false when the command has no such tag.
    /// </summary>
    bool TryGetPenetrationAcceptanceStat(out bool penetratedIsDoer, out string statID)
    {
        penetratedIsDoer = false;
        statID = "";
        if (targetCOM == null || !targetCOM.comTags.Contains("penetration")) return false;
        var requirement = targetCOM.requirements?.requirement;
        var variantRequirement = VariantID >= 0 && VariantID < targetCOM.variants.Count ? targetCOM.variants[VariantID].requirements?.requirement : null;
        foreach (var (bodyTag, stat) in PenetrationAcceptanceStats)
        {
            if ((requirement?.req_Receivers?.BodyTags?.Contains(bodyTag) ?? false) || (variantRequirement?.req_Receivers?.BodyTags?.Contains(bodyTag) ?? false))
            {
                statID = stat;
                return true;
            }
            if ((requirement?.req_Doers?.BodyTags?.Contains(bodyTag) ?? false) || (variantRequirement?.req_Doers?.BodyTags?.Contains(bodyTag) ?? false))
            {
                penetratedIsDoer = true;
                statID = stat;
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Arousal stands in for physical preparation at the acceptance stage: the penetrated side's own hidden
    /// v/a/o_acceptance stat (set per chara_status_sex_stimulation_pos level). Applies in forced contexts too.
    /// </summary>
    void ApplyArousalAcceptance(Modifiers result, bool isDoer, Character_Trainable self)
    {
        if (self == null || result.RateValue <= 0 || result.RateValue >= 100) return;
        if (!TryGetPenetrationAcceptanceStat(out var penetratedIsDoer, out var statID) || penetratedIsDoer != isDoer) return;
        if (self != (isDoer ? Doer : Receiver) || !self.Stats.HasStat(statID)) return;
        int value = (int)Math.Truncate(self.Stats.GetStatValue(statID));
        if (value == 0) return;
        result.bonus += value;
        if (result.labels) result.AddModifier(self.RefID, LocalizeDictionary.QueryThenParse("ui_actAcceptance_arousal"), value);
    }

    void ApplyActAcceptanceModifiers(Modifiers result, bool isDoer, Character_Trainable self, Character_Trainable checkTarget, bool isThreat)
    {
        if (isThreat || result.RateValue <= 0 || result.RateValue >= 100 || Package == null
            || Doer == null || Doer.RefID < 0
            || !Doer.canAct || Doer.isSleeping || Doer.isRestrained || Package.isForced
            || (Package is ActionPackage_Sex sex && (sex.UsesForcedSexSelection || sex.isStrongPenetration))
            || DoerSelfTag.Contains("raped") || DoerSelfTag.Contains("rapist")
            || ReceiverSelfTag.Contains("raped") || ReceiverSelfTag.Contains("rapist")
            || VariantID < 0 || VariantID >= targetCOM.variants.Count || targetCOM.variants[VariantID].setForce) return;

        Character_Trainable partner;
        if (Receiver != null)
        {
            if (Doer == Receiver || Receiver.RefID < 0
                || Package.DoerRefs.Count != 1 || Package.ReceiverRefs.Count != 1
                || Package.DoerRefs[0] != Doer.RefID || Package.ReceiverRefs[0] != Receiver.RefID
                || !Receiver.canAct || Receiver.isSleeping || Receiver.isRestrained) return;
            partner = isDoer ? Receiver : Doer;
            if (self != (isDoer ? Doer : Receiver)) return;
        }
        else
        {
            // Mutual / treatReceiverAsDoer commands (e.g. com_furniture_sleep): Receiver is null and checkTarget is Master.
            if (!isDoer || self != Doer || !targetCOM.requirements.TreatReceiverAsDoer
                || checkTarget == null || checkTarget == self || checkTarget.RefID < 0
                || !Package.actorRefs.Contains(checkTarget.RefID)
                || !checkTarget.canAct || checkTarget.isSleeping || checkTarget.isRestrained) return;
            partner = checkTarget;
        }

        var definition = targetCOM.GetActAcceptanceModifiers();
        if (definition == null || definition.totalMin > definition.totalMax) return;

        var relationship = self.Relationships.FindRelationshipWith(partner);
        // labelled rows only when labels are collected (Modifiers.labels)
        var rows = result.labels ? new List<KeyValuePair<string, int>>() : null;
        int termCount = 0;
        long sum = 0;
        foreach (var term in definition.terms)
        {
            if (term == null || term.min > term.max || float.IsNaN(term.scale) || float.IsInfinity(term.scale)
                || float.IsNaN(term.offset) || float.IsInfinity(term.offset)
                || !Enum.IsDefined(typeof(COM.ActAcceptanceAppliesTo), term.appliesTo)) return;

            float source;
            switch (term.source)
            {
                case COM.ActAcceptanceSource.PartnerTrust: source = relationship?.Trust ?? 0; break;
                case COM.ActAcceptanceSource.PartnerGoodwill: source = relationship?.Goodwill ?? 0; break;
                case COM.ActAcceptanceSource.PartnerDesire: source = relationship?.Desire ?? 0; break;
                default: return;
            }
            if (float.IsNaN(source) || float.IsInfinity(source)) return;
            int contribution = (int)Math.Truncate(Math.Clamp((double)source * term.scale + term.offset, term.min, term.max));
            sum += contribution;
            if (sum < int.MinValue || sum > int.MaxValue) return;
            termCount++;
            if (rows == null) continue;
            var label = LocalizeDictionary.QueryThenParse("ui_actAcceptance_" + term.source)
                + " [" + LocalizeDictionary.QueryThenParse("ui_actAcceptance_partner") + ": " + partner.FirstName
                + "; " + source.ToString("0.##") + "]";
            rows.Add(new KeyValuePair<string, int>(label, contribution));
        }

        if (termCount == 0) return;
        int total = (int)Math.Clamp(sum, definition.totalMin, definition.totalMax);
        long adjustment = (long)total - sum;
        if (adjustment < int.MinValue || adjustment > int.MaxValue) return;
        result.bonus += total;
        if (rows == null) return;
        foreach (var row in rows) result.AddModifier(self.RefID, row.Key, row.Value);
        if (adjustment != 0)
            result.AddModifier(self.RefID, LocalizeDictionary.QueryThenParse("ui_actAcceptance_cap"), (int)adjustment);
    }

    /// <summary>
    /// Calculate the willingness for 'self' to do targetCOM under influence of 'target'.<br/>
    /// Target can be nulla
    /// </summary>
    /// <param name="self"></param>
    /// <param name="target"></param>
    /// <param name="rateValue"></param>
    /// <param name="isThreat"></param>
    protected Modifiers CalculateWillingness(bool isDoer, Character_Trainable self, Character_Trainable target, bool isThreat)
    {
        bool forcedSelf = Package != null && Package.isForced
            && (Package.forcedByDoerRefusal
                ? (isDoer && Doer == self && target == p.WillingnessMaster)
                : (!isDoer && Receiver == self));
        isThreat = isThreat || forcedSelf;

        Character_Relationship rel = self.Relationships.FindRelationshipWith(target);
        // Permission sources and expiry are live; never share an initialized parent modifier between evaluations.
        Modifiers mod = new Modifiers(this.targetCOM.ParentCOM != null ? this.targetCOM.ParentCOM : this.targetCOM, isDoer, isThreat);
        mod.labels = collectModifierLabels;   // Copy() below carries it

        if (rel == null)
        {
            mod.RateValue = 100;
            return mod;
        }

        Modifiers copy = null;

        if (targetCOM.ParentCOM != null)
        {
            copy = mod.Copy();
            mod.Calculate(rel);
            copy.parent = mod;
            copy.targetCOM = targetCOM;
            copy.DCMod = 0;
            copy.Reset(null, false);

        }
        else
        {
            copy = mod.Copy();
            copy.Reset(extraCOMTags);
        }
        copy.Calculate(rel);

        // copy.bonus already holds Calculate's relationship/state bonus (obedience, mood, permissions...) - the extras
        // below add onto it. (A child COM's copy has its own bonus zeroed by Calculate; the parent's is read via RateValue.)

        if (Package.targetCOM.TimeScale > Package.Duration + 1)
        {
            if (copy.labels) copy.AddModifier(self.RefID, $"[{LocalizeDictionary.QueryThenParse("comLogs_causes_ongoing")}]", 3);
            copy.bonus += 3;
        }
        if (extraCOMTags.Contains("job") && p.job.FactionOwner != null && self.FactionManager.Factions.Contains(p.job.FactionOwner) && (target == null || target.FactionManager.Factions.Contains(p.job.FactionOwner)))
        {
            if (copy.labels) copy.AddModifier(self.RefID, $"[{LocalizeDictionary.QueryThenParse("comLogs_causes_helpingWork")}]", 2);
            copy.bonus += 2;
        }

        foreach (var i in (isDoer ? targetCOM.AcceptanceCheck.SkillBonus_Doer : targetCOM.AcceptanceCheck.SkillBonus_Receiver))
        {
            var j = self.GetSkill(i);
            if (j == null) continue;
            var k = j.GetSkillLevel;
            if (k <= 0) continue;
            if (copy.labels) copy.AddModifier(self.RefID, $"[{self.FirstName} {j.DisplayName}]", k);
            copy.bonus += k;
        }

        // tag-matched skills (validUse entries with allowAC:true) - same selftags/actiontags pairing CollectMods
        // uses for the DC-check, so e.g. "raped"/"masturbate" (carried in Doer/ReceiverSelfTag via
        // GetJobInteractionTagsFrom/GetInteractionTagsFrom) are visible here too, unlike the narrower extraCOMTags
        // this method's own baseValue/Lust checks above are limited to.
        //
        // Only applies to whichever role is functionally "receiving" this specific willingness check: the
        // Receiver always, or the Doer only when this check is Doer's willingness toward the Master (i.e. Doer
        // is being ordered, not acting on their own initiative toward the Receiver) - addiction skills represent
        // the skill owner's own craving to receive/experience something, not a reason to act on someone else.
        if (!isDoer || (p.WillingnessMaster != null && target == p.WillingnessMaster))
        {
            copy.bonus += self.Skills.GetRelevantSkills(isDoer ? DoerSelfTag : ReceiverSelfTag, isDoer ? ReceiverTargetTag : DoerTargetTag, copy, true);
        }

        // permissions of the leaf command and actual pair (PermissionDefinition.rules), incl. the migrated legacy ones
        ApplyPermissionRules(copy, isDoer, self, target);
        // the COM's own permissionBonus list can also clear hasPermission; a skipping event package runs as permitted
        if (p.SkipPermissions) copy.hasPermission = true;

        ApplyActAcceptanceModifiers(copy, isDoer, self, target, isThreat);
        ApplyArousalAcceptance(copy, isDoer, self);

        if (!isThreat && self != null && target != null && target.RefID == 0 && self.Relationships != null)
        {
            bool isRecOrActivity = extraCOMTags.Contains("recreation") || targetCOM.comTags.Contains("recreation")
                || extraCOMTags.Contains("activity") || targetCOM.comTags.Contains("activity")
                || targetCOM.comTags.Contains("followRequest");
            if (isRecOrActivity && self.Relationships.BehaviorInCooldown("hobby_warmed_0"))
            {
                if (copy.labels) copy.AddModifier(self.RefID, $"[{LocalizeDictionary.QueryThenParse("com_interaction_talk_hobby_displayName", "聊兴趣")}]", 2);
                copy.bonus += 2;
            }
            if (!targetCOM.comTags.Contains("NonInteraction") && self.Relationships.BehaviorInCooldown("tease_momentum_0"))
            {
                if (copy.labels) copy.AddModifier(self.RefID, $"[{LocalizeDictionary.QueryThenParse("com_interaction_tease_displayName", "打趣")}]", 1);
                copy.bonus += 1;
            }
            bool isWarmAtmosphereEligible = targetCOM.comTags.Contains("touch") || extraCOMTags.Contains("touch")
                || targetCOM.comTags.Contains("safe") || extraCOMTags.Contains("safe")
                || targetCOM.comTags.Contains("followRequest") || extraCOMTags.Contains("followRequest")
                || targetCOM.comTags.Contains("intimacy") || extraCOMTags.Contains("intimacy");
            if (isWarmAtmosphereEligible && self.Relationships.BehaviorInCooldown("deep_talk_atmosphere_0"))
            {
                if (copy.labels) copy.AddModifier(self.RefID, $"[{LocalizeDictionary.QueryThenParse("ui_deep_talk_atmosphere", "气氛正好")}]", 5);
                copy.bonus += 5;
            }
            if ((!targetCOM.comTags.Contains("NonInteraction") || targetCOM.comTags.Contains("followRequest")) && self.Relationships.BehaviorInCooldown("intimidated_pressure_0"))
            {
                bool isTerrified = self.GetCurrentAttitude()?.ID == "character_attitude_terrified";
                int pressureBonus = rel.Fear >= 150f ? 12 : (isTerrified || rel.Fear >= 80f) ? 8 : 5;
                if (copy.labels) copy.AddModifier(self.RefID, $"[{LocalizeDictionary.QueryThenParse("ui_intimidated_pressure", "威慑")}]", pressureBonus);
                copy.bonus += pressureBonus;

                if (rel.IsBullyVictim)
                {
                    if (copy.labels) copy.AddModifier(self.RefID, $"[{LocalizeDictionary.QueryThenParse("relationship_bully_displayName_B_is_to_A", "被欺凌者")}]", 3);
                    copy.bonus += 3;
                }

                bool hasRecording = EventUtility.HasCompromisingRecordingOf(target, self);
                if (hasRecording)
                {
                    if (copy.labels) copy.AddModifier(self.RefID, $"[{LocalizeDictionary.QueryThenParse("Opt_Threaten_recording", "录像要挟")}]", 6);
                    copy.bonus += 6;
                }
                else if (self.Relationships.GetKojoVariable(false, rel, "owed_debt") > 0 || self.Relationships.GetKojoVariable(false, rel, "known_secret") > 0)
                {
                    if (copy.labels) copy.AddModifier(self.RefID, $"[{LocalizeDictionary.QueryThenParse("Opt_Threaten_leverage", "把柄要挟")}]", 4);
                    copy.bonus += 4;
                }
            }
        }

        if (scr_System_CampaignManager.current.DebugMode && self.isImprisoned)
        {
            copy.AddModifier(self.RefID, $"[Debug_{LocalizeDictionary.QueryThenParse("comLogs_causes_restrained")}]", 0);
            copy.RateValue = 100;
        }

        return copy;
    }

    //Dictionary<int, Dictionary<string, int>> result_experiences;
    //Dictionary<int, Dictionary<string, int>> result_stats;
    /// <summary>
    /// Rate at which receiver is likely to agree to command<br/>
    /// Modifies responserate<br/>
    /// how is this different from asking doer ?
    /// </summary>
    /// <param name="responseRate"></param>
    /// <param name="isThreat"></param>
    protected void CalculateResponseRate(bool isThreat = false)
    {
        if (Receiver != null)
        {
            Modifiers m1 = CalculateWillingness(false, Receiver, p.WillingnessMaster, isThreat);
            Modifiers m2 = CalculateWillingness(false, Receiver, Doer, isThreat);
            //CalculateAcceptance(ref receiver, ref p.Master, out r1, isThreat);
            //CalculateAcceptance(ref receiver, ref doer, out r2, isThreat);

            if (p.WillingnessMaster != null && m1.RateValue > m2.RateValue)
            {
                this.modifiers.MergeModifiers(m1);
                responseRate = m1.RateValue;
                responseRateFloor = m1.minRate;
                RecentRefusalPenalty = m1.RecentRefusalPenalty;
            }
            else
            {
                this.modifiers.MergeModifiers(m2);
                responseRate = m2.RateValue;
                responseRateFloor = m2.minRate;
                RecentRefusalPenalty = m2.RecentRefusalPenalty;
            }

            receiverHasPermission = m2.hasPermission;
            hasPermission = doerHasPermission && receiverHasPermission;
            receiverHasCoercedPermission = m1.hasCoercedPermission || m2.hasCoercedPermission;
            hasCoercedPermission = doerHasCoercedPermission || receiverHasCoercedPermission;

            attitudeRate_neg_receiver = Math.Min(m1.attitudeRate_neg, m2.attitudeRate_neg);
            attitudeRate_pos_receiver = Math.Min(m1.attitudeRate_pos, m2.attitudeRate_pos);

            if (scr_System_CampaignManager.current.DebugMode) tooltip.Add("EVP Response rate: master[" + (p.WillingnessMaster == null ? "null" : p.WillingnessMaster.RefID) + "] doer[" + (Doer == null ? "null" : Doer.RefID) + "] receiver[" + (Receiver == null ? "null" : Receiver.RefID) + $"] Receiver->Master[{m1.RateValue}] Receiver->Doer[{m2.RateValue}] final[{responseRate}]");

        }
        else
        {
            responseRate = 100;
            responseRateFloor = 0;
            receiverHasPermission = true;
            hasPermission = doerHasPermission;
            receiverHasCoercedPermission = false;
            hasCoercedPermission = doerHasCoercedPermission;
        }
    }

    /// <summary>
    /// Acceptance floor (%) of the willingness picked for the request / response rate (Modifiers.minRate, from a held
    /// COM.PermissionBonus.minRate). Re-applied at roll time after every other modifier (eg. the LLM roleplay one).
    /// </summary>
    int requestRateFloor = 0, responseRateFloor = 0;

    /// <summary> rate with the floor applied last - 0/100 gates never move </summary>
    static int ApplyRateFloor(int rate, int floor)
    {
        return rate <= 0 || rate >= 100 ? rate : Math.Max(rate, floor);
    }

    /// <summary>
    /// Rate at which doer is likely to proceed with the command
    /// </summary>
    /// <param name="requestRate"></param>
    protected void CalculateRequestRate(bool isThreat = false)
    {
        // Simulate the doer's willingness only for this AP. Do not enqueue permission
        // requests or initiated grants. The receiver still goes through CalculateResponseRate.
        if (p.MachineControlledDoer)
        {
            requestRate = 100;
            requestRateFloor = RecentRefusalPenalty = 0;
            attitudeRate_neg_doer = attitudeRate_pos_doer = 0;
            if (Receiver == null)
            {
                doerHasPermission = true;
                hasPermission = true;
                doerHasCoercedPermission = false;
                hasCoercedPermission = false;
            }
            else if (!p.SkipPermissions)
            {
                var perm = new Modifiers();
                ApplyPermissionRules(perm, true, Doer, Receiver);
                doerHasPermission = perm.hasPermission;
                doerHasCoercedPermission = perm.hasCoercedPermission;
            }
            return;
        }

        Modifiers m1 = CalculateWillingness(true, Doer, p.WillingnessMaster, isThreat);
        // CalculateWillingness(target: null) short-circuits to an automatic RateValue=100 (no relationship to
        // check against) - correct when there's truly nobody to ask (no Receiver, no Master), but when a real
        // Master is ordering the Doer, that automatic 100 must not be allowed to compete against m1: it always
        // wins the max() below regardless of m1's value (RateValue is normally clamped to [5,95]), which was
        // silently bypassing the Master-ordered obedience/addiction-skill check for any Receiver-less command
        // (e.g. masturbation) every time, whether or not a Master was involved.
        Modifiers m2 = Receiver != null ? CalculateWillingness(true, Doer, Receiver, isThreat) : null;
        doerHasPermission = m2 == null ? true : m2.hasPermission;
        doerHasCoercedPermission = m1.hasCoercedPermission || (m2 != null && m2.hasCoercedPermission);

        if (m2 == null)
        {
            bool masterOrdered = p.WillingnessMaster != null && p.WillingnessMaster != Doer;
            if (masterOrdered)
            {
                this.modifiers.MergeModifiers(m1);
                requestRate = m1.RateValue;
                requestRateFloor = m1.minRate;
                RecentRefusalPenalty = m1.RecentRefusalPenalty;
            }
            else
            {
                requestRate = 100;
                requestRateFloor = 0;
                RecentRefusalPenalty = 0;
            }
        }
        else if (m1.RateValue > m2.RateValue)
        {
            this.modifiers.MergeModifiers(m1);
            requestRate = m1.RateValue;
            requestRateFloor = m1.minRate;
            RecentRefusalPenalty = m1.RecentRefusalPenalty;
        }
        else
        {
            this.modifiers.MergeModifiers(m2);
            requestRate = m2.RateValue;
            requestRateFloor = m2.minRate;
            RecentRefusalPenalty = m2.RecentRefusalPenalty;
        }

        if (scr_System_CampaignManager.current.DebugMode) tooltip.Add("EVP Request rate: master[" + (p.WillingnessMaster == null ? "null" : p.WillingnessMaster.RefID) + "] doer[" + (Doer == null ? "null" : Doer.RefID) + "] receiver[" + (Receiver == null ? "null" : Receiver.RefID) + $"] Doer->Master[{m1.RateValue}] Doer->Receiver[{(m2 == null ? "N/A" : m2.RateValue.ToString())}] final[{requestRate}]");
        //if (requestRate == 95 && (p.Master == null || p.Master == doer)) requestRate = 100;  // if no master involved, skip)

        attitudeRate_neg_doer = m2 == null ? m1.attitudeRate_neg : Math.Min(m1.attitudeRate_neg, m2.attitudeRate_neg);
        attitudeRate_pos_doer = m2 == null ? m1.attitudeRate_pos : Math.Min(m1.attitudeRate_pos, m2.attitudeRate_pos);
    }
    /////////////////////
    // Execution Codes

    /// <summary>
    /// Called on every AP Request().
    /// Request data are stored in EP and on subsequent calls by AP.Execution() will skip the Request() part
    /// </summary>
    /// <returns></returns>
    public bool Request( bool recalculateRate = false, Memory_Response forceAccept = Memory_Response.None)
    {
        //result_stats = new Dictionary<int, Dictionary<string, int>>();
        //result_experiences = new Dictionary<int, Dictionary<string, int>>();

        return TryRespond(recalculateRate, forceAccept);
    }

    /// <summary>
    /// Called for COM's executeimmediate
    /// </summary>
    /// <param name="m"></param>
    [JsonProperty] bool immediateResultEventApplied = false;

    internal bool TryMarkImmediateResultEvent()
    {
        if (immediateResultEventApplied) return false;
        immediateResultEventApplied = true;
        return true;
    }

    public void ExecuteImmediate(MessageCollect m, bool deferResultEvent = false)
    {
        if (Doer != null) targetCOM.ApplyResultsImmediate(job, p, this, attitude_doer, Doer, m == null ? null : m.exp, !deferResultEvent);
        if (Receiver != null && Receiver != Doer && Package?.ComTags?.Contains("ignored") != true) targetCOM.ApplyResultsImmediate(job, p, this, attitude_receiver, Receiver, m == null ? null : m.exp, !deferResultEvent);

    }



    /// <summary>
    /// Cleared on Execute() so no need to store any of it. But the property must 
    /// </summary>
    //[JsonProperty] public ExperienceLog m = new ExperienceLog();
    public void Execute(MessageCollect m, Memory_Response injectResult = Memory_Response.None, bool pairDC = false)
    {
        using var duelTiming = EraDuelTiming.Measure(EraDuelTiming.Phase.Effects);
        pairDCFailed = false;
        // repeat rounds of an accepted action rebuild this EP without a request: accept it (as the shared DC result used to)
        // so its parts get picked. Only for genuine repeats - an unasked EP of a first round stays unanswered.
        // Evaluate first, as ActionPackage.Request does: an unevaluated EP has request rate 0, which fails the request
        // before the receiver's response/attitude is rolled, leaving their attitude None for this round's DC and effects.
        if (response == Memory_Response.None && Package.repeated && Package.requestAccepted)
        {
            // a condom filled during the last round comes off before this one (EVP_ActOrgans)
            TakeOffFilledBeforePenetration(m);
            // the repeat keeps its forced Accept below; it only runs its own permission request (silent retry)
            RequestMissingPermissions(injectResult);
            Evaluate(true);
            ApplyPersonalityMods();
            TryRespond(false, Memory_Response.Accept);
            // a request side that failed before the receiver roll (doer at a hard 0: time-stopped, climaxing, or unconscious
            // where consciousness is required) still continues under the forced Accept - stopping it would cut the act every
            // time the penetrator climaxes - so roll the receiver here, or their attitude stays None for this round
            if (response >= Memory_Response.Accept && attitude_receiver == Memory_Attitude.None && Receiver != null && Receiver != Doer)
            {
                RollResponse(Memory_Response.Accept);
                response = Memory_Response.Accept;
            }
        }
        if (response == Memory_Response.None && injectResult != Memory_Response.None)
        {
            TryRespond(false, injectResult);
        }
        if (injectResult != Memory_Response.None)
        {
            response = injectResult;
        }

        firstExpRegistered.Clear();
        EnsureReceiverActPart();

        //if (receiver == null || doer == receiver) receiver = doer;
        //_doerInternal = null; _receiverInternal = null;
        targetCOM.ApplyCost(this, this.Package.job.isPlayerRelatedJob || m.displayOverride ? m : null);

        // clear previous tags, cuz some command have built-in random part selection we dont want both part end up in tags
        extraDoerTags = new List<string>();
        extraCOMTags = new List<string>();
        extraReceiverTags = new List<string>();
        UtilityEX.GetInteractionTagsFrom(Doer, Receiver, targetCOM, VariantID, ref extraDoerTags, ref extraCOMTags, ref extraReceiverTags);
        UtilityEX.GetJobInteractionTagsFrom(Doer, Receiver, targetCOM, this.job, ref extraDoerTags, ref extraCOMTags, ref extraReceiverTags);
        ApplyPackageInjectedTags();
        InvalidateTagCache();
        ApplyForcedPermissionRapeTags();

        // this pair's own DC, now that its parts and tags are set
        if (pairDC && response >= Memory_Response.Accept)
        {
            response = Package.RollPairDC(this);
            pairDCFailed = response == Memory_Response.Failure || response == Memory_Response.CriticalFailure;
        }

        if (response == Memory_Response.None || response == Memory_Response.Refuse)
        {// doer unwilling
            Doer.Memory.AddEntry(this);
            //(DoerSelfTag, ReceiverTargetTag, p.Master != null ? p.masterRef : (Receiver != null ? Receiver.RefID : Doer.RefID), targetCOM, VariantID, true, null, attitude_doer, Memory_Response.Refuse, Doer.Stats.MemoryLength, p.masterRef);
            if (Receiver != null && Doer != Receiver && !Package.ComTags.Contains("ignored")) Receiver.Memory.AddEntry(this);
        }
        /*
        else if (response == Memory_Response.Refuse)
        {
            Doer.Memory.AddEntry_Request(DoerSelfTag, ReceiverTargetTag, Receiver == null ? Doer.RefID : Receiver.RefID, targetCOM, VariantID, true, null, attitude_doer, response, Doer.Stats.MemoryLength, p.masterRef);
            if (Receiver != null && Doer != Receiver && !Package.ComTags.Contains("ignored")) Receiver.Memory.AddEntry_Request(ReceiverSelfTag, DoerTargetTag, Doer.RefID, targetCOM, VariantID, false, null, attitude_receiver, response, Receiver.Stats.MemoryLength, p.masterRef);
        }*/
        else if (response >= Memory_Response.Accept)
        {

            RollResult();
            ApplyFailedSocialEnergyCost(m);
            AddCoercionExperienceTags();

            if (jobSex != null && (Package is ActionPackage_Sex || targetCOM.comTags.Contains("touch")))
                jobSex.RecordSummaryAct(DoerRef, Receiver == null ? DoerRef : ReceiverRef, targetCOM, Package is ActionPackage_Sex);

            if (Package is ActionPackage_Sex)
            {
                //Debug.Log($"sexcom! {targetCOM.ID} is psex ? {(pSex == null ? "null" : "exist")} variantID {(pSex == null ? "null" : pSex.COMVariantID)}");
                if (targetCOM is COM_MadMachine machine)
                    ExecuteMadMachine(m, machine);
                else if (targetCOM is COM_EraDuelPair pair)
                    ExecuteEraDuelPair(m, pair);
                else
                    Fuck_2(m,null, Doer, targetCOM, Receiver == null ? Doer : Receiver, pSex.isStrongPenetration || pSex.targetCOM.variants[pSex.COMVariantID].setForce, response);
                if (pairDCFailed) ApplyFailedPenetrationRelationship(m);
            }
            else
            {
                //Debug.Log($"rollresult");
                // this function no longer rolls, it instead read parent injected result and see if success check

                Doer.Memory.AddEntry(this);
                if (Receiver != null && Doer != Receiver && !Package.ComTags.Contains("ignored")) Receiver.Memory.AddEntry(this);
                /*
                Doer.Memory.AddEntry_COM(DoerSelfTag, ReceiverTargetTag, Receiver == null ? Doer.RefID : Receiver.RefID, targetCOM, VariantID, true, null, Memory_Response.Accept, attitude_doer, Doer.Stats.MemoryLength, p.masterRef);
                if (Receiver != null && Doer != Receiver && !Package.ComTags.Contains("ignored")) Receiver.Memory.AddEntry_COM(ReceiverSelfTag, DoerTargetTag, Doer.RefID, targetCOM, VariantID, false, null, Memory_Response.Accept, attitude_receiver, Receiver.Stats.MemoryLength, p.masterRef);
                */

                UtilityEX.CheckExperienceGainNoStimulate(Doer, 1, true, DoerSelfTag, ReceiverTargetTag, m.exp );
                UtilityEX.CheckExperienceGainNoStimulate(Receiver, 1, false, ReceiverSelfTag, DoerTargetTag,  m.exp );
            }

            //apply results later cuz results require COM attitude end
            // called unconditionally regardless of outcome — ApplyResults itself gates the character-effect
            // results on `success`, while its result_event calls always attempt (Result_Event.Apply's own
            // requireSuccess/requireFailure fields decide whether any given one fires on this outcome)
            bool comSuccess = response == Memory_Response.Accept || response >= Memory_Response.Success;
            if (Doer != null) targetCOM.ApplyResults(job, p, this, attitude_doer, Doer, m.exp, comSuccess);
            if (Receiver != null && Receiver.RefID != Doer.RefID && !Package.ComTags.Contains("ignored")) targetCOM.ApplyResults(job, p, this, attitude_receiver, Receiver, m.exp, comSuccess);
        }

        if (Package?.PreventFirstExperience != true)
        foreach(var entry in logExps)
        {
            var unawareReason = BodyInternal_Instance.GetUnawareReason(entry.body.Owner);
            if (entry.body.NotifySexExperience(hasPermission, entry, unawareReason))
            {
                firstExpRegistered.Add(entry);
                //Debug.LogError($"FirstExperience {entry.body.DisplayNameFull}");
                // first experience loss
                string s = LocalizeDictionary.QueryThenParse("messagelog_lose_first_experience").Replace("$bodypart$", entry.body.DisplayName);
                UtilityEX.StringReplace(entry.body.Owner, ref s);
                 m.exp.AddMessage(entry.body.Owner.RefID, s);

                // kojo_after: printed right after the exp block (the red line above), not after the round's other "after" lines
                var kol = GetFirstExperienceKojo(entry, this, hasPermission, unawareReason, m.exp);
                if (kol != null)
                {
                    m.AddKojoAfter(kol);
                    var room = entry.body.Owner.CurrentRoom;
                    if (room != null && room.HasRecording) room.NotifyKojoCollect(kol, MessageCollect_Type.kojo_after);
                }

                var att = isReceiver(entry.body.Owner) ? attitude_receiver : attitude_doer;
                if (hasPermission) att = (Memory_Attitude)Math.Min((int)(att+1), (int)Memory_Attitude.Love);
                else att = (Memory_Attitude)Math.Max((int)(att - 1), (int)Memory_Attitude.Hate);

                int partner = entry.targetRef;
                if (partner >= 0 && Package?.DuelProjection == true)
                    partner = scr_System_CampaignManager.current.FindInstanceByID(partner)?.SocialIdentity.RefID ?? partner;
                else if (partner >= 0)
                    partner = EraDuelTouch.MemoryPartner(partner);
                var memInst2 = new MemInstance(new List<int>() { partner }, new List<string>() { "important" }, "", -1, -1, false, Memory_Response.Accept, att,
                    unawareReason != BodyInternal_Instance.UnawareReason.None ? entry.body.UnawareExperienceDesc : entry.body.FirstExperienceDesc);
                var mem = entry.body.Owner.SocialIdentity.Memory.AddEntry(memInst2, new List<string>() { "important" }, -2, true);
            }
            else
            {
                //Debug.LogError($"FirstExperience match failed on {entry.body.DisplayNameFull}");

            }
        }
        logExps.Clear();
                                

    }

    /// <summary>
    /// Failed social interactions cost extra Energy (-2 on Failure, -3 on CriticalFailure) on top of the base
    /// interaction Energy cost, logged through the same stat-modification path as ApplyCost.
    /// </summary>
    void ApplyFailedSocialEnergyCost(MessageCollect m)
    {
        if (Package?.IgnoreStatCost == true) return;
        float extraCost = response == Memory_Response.CriticalFailure ? 3f
            : (response == Memory_Response.Failure ? 2f : 0f);
        if (extraCost <= 0f) return;

        var costMsg = (this.Package?.job != null && this.Package.job.isPlayerRelatedJob) || (m != null && m.displayOverride) ? m : null;
        bool optionalStatCost = Package?.OptionalStatCost == true;

        void Deduct(Character_Trainable actor, List<string> tags)
        {
            if (actor == null || actor.Stats == null || actor.Stats.isConsciousnessUnconscious || actor.isTimeStopped) return;
            if (tags == null || !tags.Contains("social") || tags.Contains("NonInteraction")) return;
            float cost = optionalStatCost ? Math.Min(actor.Stats.Energy.Value, extraCost) : extraCost;
            if (cost <= 0f) return;
            float delta = actor.Stats.Energy.ApplyAndGetDelta(-cost);
            if (delta != 0) costMsg?.exp.AddStats(actor.RefID, "stats_derived_extended_energy", delta);
        }

        Deduct(Doer, DoerTargetTag);
        if (Receiver != null && Receiver != Doer && Package?.ComTags?.Contains("ignored") != true)
            Deduct(Receiver, ReceiverTargetTag);
    }

    /// <summary>
    /// Result check success or failure will change initial attitude
    /// </summary>
    protected void RollResult(MessageCollect m = null)
    {
        initialAttitude_doer = attitude_doer;
        initialAttitude_receiver = attitude_receiver;

        int responseStep = (int)Memory_Response.None;
        if (response >= Memory_Response.Success) responseStep = response - Memory_Response.Failure;
        else if (response >= Memory_Response.CriticalFailure) responseStep = response - Memory_Response.Success;
        // increase initial attitude by steps in success
        // For sex: on failure the doer (active partner) is spared and only the receiver takes the penalty - unless the
        // receiver is the penetrator (penetrated doer), whose climax is never penalized; the penetrated doer takes extra pain instead (Penetrate)
        bool sexFailure = Package is ActionPackage_Sex && responseStep < 0;
        bool skipDoerPenalty = sexFailure;
        bool skipReceiverPenalty = sexFailure && TryGetPenetration(out var penetrator, out _) && penetrator.Owner == Receiver;
        if (!skipDoerPenalty && attitude_doer != Memory_Attitude.None) attitude_doer = (Memory_Attitude)Math.Max((int)Memory_Attitude.Hate, Math.Min((int)Memory_Attitude.Love, (int)attitude_doer + responseStep));
        if (!skipReceiverPenalty && attitude_receiver != Memory_Attitude.None) attitude_receiver = (Memory_Attitude)Math.Max((int)Memory_Attitude.Hate, Math.Min((int)Memory_Attitude.Love, (int)attitude_receiver + responseStep));
    }

    [JsonIgnore] public string Description_Begin { get {
            string s = targetCOM.variants[VariantID].GetDescription_Begin(targetCOM, this);
            if (s.Contains("$DEFAULT$")) s = s.Replace("$DEFAULT$", Package.job.ep_begin);
            UtilityEX.StringReplace(this, ref s);
            s = targetCOM.Replace(s);
            if (Package != null) s = Package.keyReplace(s);
            return s; } }
    [JsonIgnore] public string Description_Ongoing { get {
            // an AP that failed Validate() (e.g. agent-mode aborted-at-completion, recorded via ActionPackageRecords) has no variant
            if (VariantID < 0) return "";
            string s = targetCOM.variants[VariantID].GetDescription_Ongoing(targetCOM, this);
            if (s.Contains("$DEFAULT$")) s = s.Replace("$DEFAULT$", Package.job.ep_ongoing);
            UtilityEX.StringReplace(this, ref s);
            s = targetCOM.Replace(s);
            if (Package != null) s = Package.keyReplace(s);
            return s;
    } }

    [JsonIgnore] public string Description_Remove { get {
            if (VariantID < 0) return "";
            string s = targetCOM.variants[VariantID].GetDescription_Remove(targetCOM, this);
            if (s.Contains("$DEFAULT$")) s = s.Replace("$DEFAULT$", Package.job.ep_abort);
            UtilityEX.StringReplace(this, ref s);
            s = targetCOM.Replace(s);
            if (Package != null) s = Package.keyReplace(s);
            return s;

        } }
    [JsonIgnore] public string Description_After { get { 
            string s = targetCOM.variants[VariantID].GetDescription_After(targetCOM, this);
            if (s.Contains("$DEFAULT$")) s = s.Replace("$DEFAULT$", "");
            UtilityEX.StringReplace(this, ref s);
            s = targetCOM.Replace(s);
            if (Package != null) s = Package.keyReplace(s);
            return s;
        } }

    /// <summary>
    /// rewritten on RollRequest()
    /// </summary>
    [JsonProperty] protected string checkResults_doer = "";
    [JsonProperty] protected string checkResults_doer_short = "";
    [JsonProperty] protected string checkResults_receiver = "";
    [JsonProperty] protected string checkResults_receiver_short = "";

    public APJSON epjson = null;

    string diceroll_autosuccess = LocalizeDictionary.QueryThenParse("ui_diceroll_autosuccess");
    string diceroll_autofailure = LocalizeDictionary.QueryThenParse("ui_diceroll_autofailure");
    string diceroll_forcedsuccess = LocalizeDictionary.QueryThenParse("ui_diceroll_forcedsuccess");
    string diceroll_forcedfailure = LocalizeDictionary.QueryThenParse("ui_diceroll_forcedfailure");
    string diceroll_success = LocalizeDictionary.QueryThenParse("ui_diceroll_success");
    string diceroll_failure = LocalizeDictionary.QueryThenParse("ui_diceroll_failure");

    /// <summary>
    /// Returns the auto-success/auto-failure/forced-success/forced-failure display text when the outcome
    /// is guaranteed (either the rate is at an extreme, a PersonalityAcceptanceMod forced the response,
    /// or the caller passed an explicit forceSuccess override e.g. via ForceRespond()/强行要求 or an
    /// LLM-injected epjson.command_result),
    /// or null when the normal dice-roll text should be shown instead.
    /// judged: the forceSuccess came from an LLMVerdict-mode ruling - labeled as judged, not forced.
    /// </summary>
    private string DiceRollAutoText(int rate, Memory_Response forcedResponse, Memory_Response forceSuccess = Memory_Response.None, bool judged = false)
    {
        if (forceSuccess >= Memory_Response.Accept) return judged ? LocalizeDictionary.QueryThenParse("ui_diceroll_judgedsuccess") : diceroll_forcedsuccess;
        if (forceSuccess > Memory_Response.None && forceSuccess < Memory_Response.Accept) return judged ? LocalizeDictionary.QueryThenParse("ui_diceroll_judgedfailure") : diceroll_forcedfailure;
        if (forcedResponse >= Memory_Response.Accept || rate >= 100) return diceroll_autosuccess;
        if ((forcedResponse > Memory_Response.None && forcedResponse < Memory_Response.Accept) || rate <= 0) return diceroll_autofailure;
        return null;
    }

    /// <summary>
    /// Internal method. Run after data initialized. 
    /// read and build all relevant data structure that are required for evaluation
    /// </summary>
    protected bool RollRequest(Memory_Response forceSuccess = Memory_Response.None)
    {
        bool returnVal = true;
        int diceroll = Dice(1, 21, 0);

        if (this.Doer.isTemporaryActor && !p.DuelProjection && !EraDuelTouch.IsGuest(this.Doer))
            forceSuccess = Memory_Response.Accept;

        // A Doer acting on their own (no Master, or Master == Doer) at rate 100 ignores an injected Refuse. A
        // Master-ordered Doer at rate 100 (restrained/cannotRefuse/...) must still honor it, so it falls
        // through to the epjson branch below - except in the LLMOutcomeMode hard-gate modes, where 100 wins.
        bool masterOrdered = p.WillingnessMaster != null && p.WillingnessMaster != Doer;
        bool injectedRefuse = epjson != null && epjson.command_result != Memory_Response.None && epjson.command_result < Memory_Response.Accept;
        bool hardGates = LLMOutcomeRules.RespectsHardGates(epjson);
        bool injectOverridesMax = masterOrdered && injectedRefuse && !hardGates;

        // RoleplayModifier mode: the roleplay acceptance bonus, never moving a 0/100 gate. A self-acting
        // doer's automatic 100 is their own will, not a game gate.
        int rate = ApplyRateFloor(LLMOutcomeRules.ApplyACModifier(requestRate, epjson, masterOrdered || requestRate <= 0), requestRateFloor);
        int reverseRate = 20 - (int)(rate / 5);

        if (rate <= 0) returnVal = false;
        else if (rate >= 100 && !injectOverridesMax) returnVal = true;
        else
        {
            if (scr_System_CampaignManager.current.DeterministicRolls) diceroll = rate >= scr_System_CampaignManager.current.DeterministicThreshold ? 20 : 1;

            if (epjson != null && epjson.command_result != Memory_Response.None) returnVal = epjson.command_result >= Memory_Response.Accept;
            else if (forceSuccess >= Memory_Response.Accept) returnVal = true;
            else if (forceSuccess > Memory_Response.None && forceSuccess < Memory_Response.Accept) returnVal = false;
            else if (forcedResponse_doer != Memory_Response.None) returnVal = forcedResponse_doer >= Memory_Response.Accept;
            else if (rate >= 100) returnVal = true;
            else if (rate <= 0) returnVal = false;
            else if (diceroll <= 1) returnVal = false; // rate <= 95 allow crit failure
            else if (diceroll >= 20) returnVal = true; // rate >= 5 allow crit success
            else returnVal = diceroll >= reverseRate;
        }

        // LLMVerdict: a real gate (0%, or a Master-ordered 100%) contradicting the ruling - report it back
        if (hardGates && epjson.command_result != Memory_Response.None && (masterOrdered || rate <= 0)
            && (rate <= 0 || rate >= 100) && returnVal != (epjson.command_result >= Memory_Response.Accept))
            epjson.hardGateOverride = true;

        RollAttitude(ref attitudeRate_pos_doer, ref attitudeRate_neg_doer, ref attitude_doer, true);
        initialAttitude_doer = attitude_doer;

        if (returnVal) response = Memory_Response.Accept;
        else response = Memory_Response.Refuse;

        List<string> mods = modifiers.GetModifiersByRefID(Doer.RefID);
        if (rate != requestRate) mods.Add(LocalizeDictionary.QueryThenParse("ui_diceroll_roleplayMod") + epjson.ac_modifier.ToString("+0;-#"));
        // an LLM-injected result outranks forceSuccess above, but only takes effect inside the rate extremes
        // (plus the Master-ordered Refuse-at-100 case)
        var injectedDoer = (epjson != null && rate > 0 && (rate < 100 || injectOverridesMax)) ? epjson.command_result : Memory_Response.None;
        bool judged = injectedDoer != Memory_Response.None && epjson.outcomeMode == LLMOutcomeMode.LLMVerdict;
        var autoDoer = DiceRollAutoText(rate, forcedResponse_doer, injectedDoer != Memory_Response.None ? injectedDoer : forceSuccess, judged);
        //if (forceSuccess != Memory_Response.None) Debug.LogError("forceSuccess");
        checkResults_doer = $"{Doer.FirstName}: D20{(mods.Count > 0 ? " + "+ String.Join(" + ", mods) : "")} = {(autoDoer ?? $"{diceroll} {(returnVal ? ">=" : "<")} {reverseRate}" )}, {LocalizeDictionary.QueryThenParse($"Memory_Response_{Response}")} ({attitude_doer})";
        checkResults_doer_short = $"({Doer.FirstName}) {targetCOM.DisplayName(VariantID)}: {(autoDoer ?? $"({rate}%) => {(returnVal ? diceroll_success : diceroll_failure)}, {(Response > Memory_Response.Refuse ? (ReceiverAttitude > Memory_Attitude.None ? ReceiverAttitude.ToString() : DoerAttitude.ToString()) : Response.ToString())}")}";

        return returnVal;
    }

    /// <summary>
    /// Response rate 25% neg 50% neutral 25% pos
    /// </summary>
    /// <param name="receiver"></param>
    /// <param name="rel"></param>
    /// <param name="targetCOM"></param>
    /// <param name="isPositive"></param>
    /// <returns></returns>

    private bool RollResponse(Memory_Response forceSuccess = Memory_Response.None)
    {
        bool returnVal = true;
        // first find if doer is willing
        int diceroll = Dice(1, 21, 1);

        if (Receiver == null)
        {
            returnVal = true;
            checkResults_receiver = "";
            checkResults_receiver_short = "";
            attitude_receiver = Memory_Attitude.None;
            initialAttitude_receiver = Memory_Attitude.None;
        }
        else if (Receiver.RefID == 0)
        {
            // the player is never refused on their behalf (a player option menu could decide later), but still has an
            // attitude like any receiver (relationships, memory, pleasure/pain scaling, DC skills, failed-DC drop).
            // The check text is debug-only: the UI shows the doer's check when the player is the receiver (ShowsReceiverCheck).
            returnVal = true;
            RollAttitude(ref attitudeRate_pos_receiver, ref attitudeRate_neg_receiver, ref attitude_receiver, false);
            initialAttitude_receiver = attitude_receiver;
            checkResults_receiver = $"{Receiver.FirstName}: {diceroll_autosuccess} ({attitude_receiver})";
            checkResults_receiver_short = $"({Doer.FirstName} -> {Receiver.FirstName}) {targetCOM.DisplayName(VariantID)}: {diceroll_autosuccess}, {attitude_receiver}";
        }
        else
        {
            // RoleplayModifier mode: the roleplay acceptance bonus, never moving a 0/100 gate
            int rate = ApplyRateFloor(LLMOutcomeRules.ApplyACModifier(responseRate, epjson), responseRateFloor);

            if (scr_System_CampaignManager.current.DeterministicRolls) diceroll = rate >= scr_System_CampaignManager.current.DeterministicThreshold ? 20 : 1;

            int reverseRate = 20 - (int)(rate / 5);

            // LLMOutcomeMode hard-gate modes: a 0/100 rate outranks the injected result (0% can mean the
            // receiver is incapable of the action for game reasons). GameRolls keeps the legacy order.
            bool gated = LLMOutcomeRules.RespectsHardGates(epjson) && (rate <= 0 || rate >= 100);

            if (gated) returnVal = rate >= 100;
            else if (epjson != null && epjson.command_result != Memory_Response.None) returnVal = epjson.command_result >= Memory_Response.Accept;
            else if (forceSuccess >= Memory_Response.Accept) returnVal = true;
            else if (forceSuccess > Memory_Response.None && forceSuccess < Memory_Response.Accept) returnVal = false;
            else if (forcedResponse_receiver != Memory_Response.None) returnVal = forcedResponse_receiver >= Memory_Response.Accept;
            else if (rate == 0) returnVal = false;
            else if (rate == 100) returnVal = true;
            else if (diceroll <= 1) returnVal = false; // rate <= 95 allow crit failure
            else if (diceroll >= 20) returnVal = true; // rate >= 5 allow crit success
            else returnVal = diceroll >= reverseRate;

            if (gated && epjson.command_result != Memory_Response.None && returnVal != (epjson.command_result >= Memory_Response.Accept))
                epjson.hardGateOverride = true;

            if (returnVal) response = Memory_Response.Accept;
            else response = Memory_Response.Refuse;

            RollAttitude(ref attitudeRate_pos_receiver, ref attitudeRate_neg_receiver, ref attitude_receiver, false);
            initialAttitude_receiver = attitude_receiver;
            List<string> mods = modifiers.GetModifiersByRefID(Receiver.RefID);
            if (rate != responseRate) mods.Add(LocalizeDictionary.QueryThenParse("ui_diceroll_roleplayMod") + epjson.ac_modifier.ToString("+0;-#"));

            var injectedReceiver = (epjson != null && !gated) ? epjson.command_result : Memory_Response.None;
            bool judged = injectedReceiver != Memory_Response.None && epjson.outcomeMode == LLMOutcomeMode.LLMVerdict;
            var autoReceiver = DiceRollAutoText(rate, forcedResponse_receiver, injectedReceiver != Memory_Response.None ? injectedReceiver : forceSuccess, judged);
            checkResults_receiver = $"{Receiver.FirstName}: D20{(mods.Count > 0 ? " + "+String.Join(" + ", mods) : "")} = {(autoReceiver ?? $"{diceroll} {(returnVal ? ">=" : "<")} {reverseRate}")}, {LocalizeDictionary.QueryThenParse($"Memory_Response_{Response}")} ({attitude_receiver})";
            checkResults_receiver_short = $"({Doer.FirstName}{(Receiver == null || Receiver == Doer ? "" : " -> " + Receiver.FirstName)}) {targetCOM.DisplayName(VariantID)}: {(autoReceiver ?? $"({rate}%) => {(returnVal ? diceroll_success : diceroll_failure)}, {(Response > Memory_Response.Refuse ? (ReceiverAttitude > Memory_Attitude.None ? ReceiverAttitude.ToString() : DoerAttitude.ToString()) : Response.ToString())}")}";

        }
        return returnVal;
    }

    /// <summary>
    /// Whether the receiver's acceptance check is the one shown (and its rate used). A player receiver is never refused on
    /// their behalf, so the doer's check is shown instead; the player's automatic-success text remains for debugging.
    /// </summary>
    [JsonIgnore] bool ShowsReceiverCheck
    {
        get
        {
            return response > Memory_Response.None && Receiver != null && Receiver.RefID != 0
                && checkResults_receiver != "" && checkResults_receiver_short != "";
        }
    }

    public int GetSuccessRate()
    {
        bool hasReceiver = ShowsReceiverCheck;
        if (hasReceiver)
        {
            return responseRate;
        }
        else
        {
            return requestRate;
        }
    }

    public string GetCheckPrevalidation(bool includeparent, bool modOnly, bool trued20falsed100)
    {
        Evaluate(true);
        if (RollRequest() && RollResponse())
        {
            // response = Memory_Response.None;
            // result = "[" + doer.FirstName + "] is unwilling to do [" + targetCOM.displayName + "] on/with [" + receiver.FirstName + "]";
        }
        bool hasReceiver = ShowsReceiverCheck;

        string ss = "";

        if (hasReceiver)
        {
            if (modOnly) return String.Join(" + ", modifiers.GetModifiersByRefID(Receiver.RefID, includeparent, trued20falsed100));
            List<string> mods = modifiers.GetModifiersByRefID(Receiver.RefID, includeparent);
            ss += $"{Receiver.FirstName} Acceptance check: D20{(mods.Count > 0 ? " + " + String.Join(" + ", mods) : "")} {(responseRate >= 100 ? diceroll_autosuccess : $">=? {20 - (int)(responseRate / 5)}")}{(includeparent ? $", positive attitude rate {attitudeRate_pos_receiver}%, negative attitude rate {attitudeRate_neg_receiver}%" : "")}";
        }
        else
        {
            if (modOnly) return String.Join(" + ", modifiers.GetModifiersByRefID(Doer.RefID, includeparent, trued20falsed100));
            List<string> mods = modifiers.GetModifiersByRefID(Doer.RefID, includeparent);
            ss += $"{Doer.FirstName} Acceptance check: D20{(mods.Count > 0 ? " + " + String.Join(" + ", mods) : "")} {(requestRate >= 100 ? diceroll_autosuccess : $">=? {20 - (int)(requestRate / 5)}")}{(includeparent ? $", positive attitude rate {attitudeRate_pos_doer}%, negative attitude rate {attitudeRate_neg_doer}%" : "")}";
        }
        return ss;
    }


    public string GetCheckResult(bool full = false)
    {
        bool hasReceiver = ShowsReceiverCheck;

        string ss = "";

        if (hasReceiver)
        {
            bool showDoer = p != null && p.Master != null && p.Master != Doer && Doer != null && Doer.RefID != 0;
            string doerText = showDoer ? (full ? checkResults_doer : checkResults_doer_short) : "";
            string receiverText = full ? checkResults_receiver : checkResults_receiver_short;
            ss = !string.IsNullOrEmpty(doerText) ? $"{doerText}\n{receiverText}" : receiverText;
        }
        else ss += full ? checkResults_doer : checkResults_doer_short;
        
        return ss;
    }

    [JsonIgnore]
    public bool isSingleActor
    {
        get
        {
            return this.receiverRef == this.doerRef || this.receiverRef < 0;
        }
    }
    [JsonIgnore]
    public bool skipCheckResult
    {
        get
        {
            return this.doerRef == 0 && isSingleActor;
        }
    }

    [JsonProperty] protected Memory_Attitude attitude_doer = Memory_Attitude.None, attitude_receiver = Memory_Attitude.None;
    [JsonProperty] protected Memory_Attitude initialAttitude_doer = Memory_Attitude.None, initialAttitude_receiver = Memory_Attitude.None;
    [JsonIgnore] public Memory_Attitude InitialDoerAttitude { get { return initialAttitude_doer; } }
    [JsonIgnore] public Memory_Attitude InitialReceiverAttitude { get { return initialAttitude_receiver; } }
    [JsonProperty] Memory_Response response = Memory_Response.None;

    [JsonIgnore] public Memory_Response Response { get { return response; } }

    /// <summary>
    /// True when the doer's own request roll (not the receiver's response roll) is what caused a refusal.
    /// Set fresh on every TryRespond() call.
    /// </summary>
    [JsonIgnore] private bool refusalCausedByDoer = false;
    [JsonIgnore] public bool RefusalCausedByDoer { get { return refusalCausedByDoer; } }

    public List<string> tooltip = new List<string>();

    /// <summary>
    /// Build the acceptance-check modifier labels (check results, GetCheckPrevalidation / LLM). False for validation-only
    /// packages (ActionPackage.Evaluate keeps only the rates): rates and bonuses are unchanged, only the label text is skipped.
    /// </summary>
    [JsonIgnore] public bool collectModifierLabels = true;

    public void NotifyInterrupt()
    {
        this.response = Memory_Response.Interrupted;
    }

    /// <summary>
    /// Combination of evaluate and request
    /// </summary>
    /// <param name="forceAccept">accept regardless of the roll (event-forced, ActionPackage.ForceAccept); DebugMode always does</param>
    public void ForceRespond(bool forceAccept = false)
    {
        TryRespond(true, forceAccept || scr_System_CampaignManager.current.DebugMode ? Memory_Response.Accept : Memory_Response.None);
    }

    protected bool TryRespond(bool recalculateRate = false, Memory_Response forceSuccess = Memory_Response.None)
    {
        /// <summary>
        /// Store all check-influencing factors by dictionary %query% string key
        /// </summary>

        // AP requests refresh before ApplyPersonalityMods; do not erase those authored modifiers here.
        if (recalculateRate) Evaluate();

        refusalCausedByDoer = false;

        // unwilling todo
        if (!RollRequest(forceSuccess))
        {
            refusalCausedByDoer = true;
           // response = Memory_Response.None;
            // result = "[" + doer.FirstName + "] is unwilling to do [" + targetCOM.displayName + "] on/with [" + receiver.FirstName + "]";
        }
        else if (!RollResponse(forceSuccess))
        {
            // deduce cost for successful response
            //if (!RollResponse(forceSuccess)) response = Memory_Response.Refuse;
           // else response = Memory_Response.Accept;
        }

        // forceSuccess carries DC-grade results and event/debug forced acceptance (also past a hard 0), but an effective
        // injected (LLM) refusal outranks forced acceptance, as in RollRequest/RollResponse and at execution
        // (RollPairDC / the AP's injectResult) - otherwise the request stage reports accepted and execution then refuses
        bool injectedRefusal = epjson != null && epjson.command_result != Memory_Response.None
            && epjson.command_result < Memory_Response.Accept && !epjson.hardGateOverride;
        // the rolls accepted despite an injected refusal - it was overruled without a hard-gate flag (a self-acting doer at
        // 100% whose refusal no NPC receiver applied, or a player receiver, who is never refused on their behalf): flag it so
        // every consumer treats it as overruled and the model is told (LLMOutcomeRules.GateOverrideNote)
        if (injectedRefusal && response >= Memory_Response.Accept)
        {
            epjson.hardGateOverride = true;
            injectedRefusal = false;
        }
        if (forceSuccess != Memory_Response.None && !(injectedRefusal && forceSuccess >= Memory_Response.Accept)) response = forceSuccess;

        CommitPendingPermissionGrants(forceSuccess);

        if (targetCOM != null && response >= Memory_Response.Accept)
        {
            // EVP_ActOrgans: prefers an organ wearing an empty condom, same rule the permission context predicted with
            if (doerInternal == null) doerInternal = PickActOrgan(true);
            if (receiverInternal == null) receiverInternal = PickActOrgan(false);
            if (targetCOM.doerExtraActTags.Count > 0 && doerExtraInternals.Count < 1) PickExtraDoerOrgans();
        }
        else
        {
            //Debug.LogError("resetting internals");
            doerInternal = null;
            receiverInternal = null;
            sexToyItemRef = -1;
            ClearExtraDoerOrgans();
            tracePart_doer = "";
            tracePart_receiver = "";
        }


        return response >= Memory_Response.Accept;
    }

    [JsonProperty] Modifiers modifiers = new Modifiers();
    [JsonProperty] Modifiers modifiers_child = new Modifiers();

    // ------------------------
    // PersonalityAcceptanceMod support: forced response/attitude overrides + a named attitude-rate modifier.
    // ------------------------

    Memory_Response forcedResponse_doer = Memory_Response.None, forcedResponse_receiver = Memory_Response.None;
    Memory_Attitude forcedAttitude_doer = Memory_Attitude.None, forcedAttitude_receiver = Memory_Attitude.None;

    public void SetForcedResponse(bool isDoer, Memory_Response r, string explanation = "")
    {
        if (isDoer) forcedResponse_doer = r;
        else forcedResponse_receiver = r;

        if (explanation != "" && collectModifierLabels)
        {
            int refID = isDoer ? DoerRef : ReceiverRef;
            modifiers.AddModifier(refID, LocalizeDictionary.QueryThenParse(explanation), 0);
        }
    }

    public void SetForcedAttitude(bool isDoer, Memory_Attitude a)
    {
        if (isDoer) forcedAttitude_doer = a;
        else forcedAttitude_receiver = a;
    }

    string forcedKojoEventID_doer = "", forcedKojoEventID_receiver = "";

    public void SetForcedKojoEventID(bool isDoer, string eventID)
    {
        if (isDoer) forcedKojoEventID_doer = eventID;
        else forcedKojoEventID_receiver = eventID;
    }

    public string GetForcedKojoEventID(bool isDoer)
    {
        return isDoer ? forcedKojoEventID_doer : forcedKojoEventID_receiver;
    }

    public void AddAttitudeModifier(bool isDoer, string explanation, int value)
    {
        if (isDoer)
        {
            if (value > 0) attitudeRate_pos_doer = Math.Clamp(attitudeRate_pos_doer + value, 0, 100);
            else attitudeRate_neg_doer = Math.Clamp(attitudeRate_neg_doer - value, 0, 100);
        }
        else
        {
            if (value > 0) attitudeRate_pos_receiver = Math.Clamp(attitudeRate_pos_receiver + value, 0, 100);
            else attitudeRate_neg_receiver = Math.Clamp(attitudeRate_neg_receiver - value, 0, 100);
        }
        tooltip.Add($"{explanation}{value.ToString("+0;-#")}");
    }

    /// <summary>
    /// Adds value D20 points to isDoer's side of the acceptance check (request rate for the doer, response rate for
    /// the receiver; +1 = +5%, clamped 5-95 like Modifiers.RateValue) and lists it with the check's modifiers. A 0/100
    /// gate never moves. Applied after Evaluate, which recalculates both rates and clears the modifiers - so a
    /// re-applied mod never stacks.
    /// </summary>
    public void AddAcceptanceModifier(bool isDoer, string explanation, int value)
    {
        if (isDoer) requestRate = ShiftRate(requestRate, value);
        else responseRate = ShiftRate(responseRate, value);

        if (!collectModifierLabels) return;
        int refID = isDoer ? DoerRef : ReceiverRef;
        modifiers.AddModifier(refID, explanation != "" ? LocalizeDictionary.QueryThenParse(explanation) : "", value);
    }

    static int ShiftRate(int rate, int value)
    {
        return rate <= 0 || rate >= 100 ? rate : Math.Clamp(rate + value * 5, 5, 95);
    }

    List<PersonalityAcceptanceMod> _doerAcceptanceMods = null;
    List<PersonalityAcceptanceMod> _receiverAcceptanceMods = null;

    public void ApplyPersonalityMods()
    {
        bool controlled = p?.MachineControlledDoer == true;
        if (!controlled && _doerAcceptanceMods == null)
        {
            _doerAcceptanceMods = new List<PersonalityAcceptanceMod>();
            if (Doer != null)
            {
                var doerLocaleMemberType = Doer.FactionManager.CurrentLocaleMemberType != Doer.FactionManager.CurrentActiveMemberType ? Doer.FactionManager.CurrentLocaleMemberType : null;
                List<PersonalityAcceptanceMod> doerQuestMods = null;
                if (Doer.HasQuestOverride(QuestOverrideType.AcceptanceMod))
                {
                    doerQuestMods = new List<PersonalityAcceptanceMod>();
                    Doer.CollectQuestAcceptanceMods(doerQuestMods);
                }
                Doer.Relationships.Personality.CollectApplicableAcceptanceMods(Doer, true, Receiver, this, ref tooltip, _doerAcceptanceMods, Doer.FactionManager.CurrentActiveMemberType?.AcceptanceMods, doerLocaleMemberType?.AcceptanceMods, Doer.FactionManager.CurrentActiveActivity?.AcceptanceMods, doerQuestMods);
            }
        }
        if (!controlled)
            foreach (var mod in _doerAcceptanceMods) mod.Apply(this, Doer, Receiver);

        if (Receiver != null)
        {
            if (_receiverAcceptanceMods == null)
            {
                _receiverAcceptanceMods = new List<PersonalityAcceptanceMod>();
                var receiverLocaleMemberType = Receiver.FactionManager.CurrentLocaleMemberType != Receiver.FactionManager.CurrentActiveMemberType ? Receiver.FactionManager.CurrentLocaleMemberType : null;
                List<PersonalityAcceptanceMod> receiverQuestMods = null;
                if (Receiver.HasQuestOverride(QuestOverrideType.AcceptanceMod))
                {
                    receiverQuestMods = new List<PersonalityAcceptanceMod>();
                    Receiver.CollectQuestAcceptanceMods(receiverQuestMods);
                }
                Receiver.Relationships.Personality.CollectApplicableAcceptanceMods(Receiver, false, Doer, this, ref tooltip, _receiverAcceptanceMods, Receiver.FactionManager.CurrentActiveMemberType?.AcceptanceMods, receiverLocaleMemberType?.AcceptanceMods, Receiver.FactionManager.CurrentActiveActivity?.AcceptanceMods, receiverQuestMods);
            }
            foreach (var mod in _receiverAcceptanceMods) mod.Apply(this, Receiver, Doer);
        }

        // a bonus from outside the command (ActionPackage.externalAcceptanceBonus, e.g. an event's commandAcceptanceBonus)
        var bonus = p?.externalAcceptanceBonus;
        if (bonus != null && bonus.value != 0)
        {
            if (Doer != null && Doer.RefID == bonus.deciderRef) AddAcceptanceModifier(true, bonus.explanation, bonus.value);
            else if (Receiver != null && Receiver.RefID == bonus.deciderRef) AddAcceptanceModifier(false, bonus.explanation, bonus.value);
        }

        ApplyActivityAcceptanceBonus();
    }

    /// <summary>Every request can benefit from shared live participation, even when the command itself is unbound.</summary>
    void ApplyActivityAcceptanceBonus()
    {
        var campaign = scr_System_CampaignManager.current;
        if (p == null || campaign == null) return;

        Job_Activity FindCompanionActivity(Character_Trainable requester, Character_Trainable decider)
        {
            if (requester == null || decider == null || requester == decider) return null;
            if (p.ActivityExecutionRef >= 0)
            {
                var bound = campaign.FindJobInstanceByID(p.ActivityExecutionRef, false) as Job_Activity;
                return bound != null && bound.SharesActivityCompanionGroup(requester, decider) ? bound : null;
            }
            var tempRefs = campaign.TemporaryJobRefs;
            if (tempRefs != null)
            {
                for (int i = 0; i < tempRefs.Count; i++)
                {
                    if (campaign.FindJobInstanceByID(tempRefs[i], false) is Job_Activity activity
                        && activity.SharesActivityCompanionGroup(requester, decider))
                        return activity;
                }
            }
            return null;
        }

        void ApplyFor(bool isDoer, Character_Trainable requester, Character_Trainable decider)
        {
            var activity = FindCompanionActivity(requester, decider);
            if (activity == null) return;

            int bonus = activity.VisitAcceptanceBonus;
            if (bonus != 0) AddAcceptanceModifier(isDoer, "Activity companion", bonus);

            // Confirmed booked groupmates at the venue (Gathering or Launched) should not lock out the booked
            // activity's own commands or basic chat unless the NPC is actively hostile or hard-gated.
            if (decider.RefID == 0 || !activity.SharesConfirmedVenueGroup(requester, decider)) return;
            if (p.ActivityExecutionRef != activity.RefID && !activity.IsBookedActivityOrChatCommand(targetCOM)) return;

            var forcedAtt = isDoer ? forcedAttitude_doer : forcedAttitude_receiver;
            var forcedResp = isDoer ? forcedResponse_doer : forcedResponse_receiver;
            if (forcedAtt == Memory_Attitude.Hate) return;
            if (forcedResp != Memory_Response.None && forcedResp < Memory_Response.Accept) return;

            var rel = decider.Relationships?.FindRelationshipWith(requester);
            if (rel != null && rel.Badwill >= 100f && rel.Badwill > rel.Goodwill) return;

            int floor = campaign.DeterministicThreshold;
            if (isDoer)
            {
                if (requestRate > 0 && requestRate < floor) requestRate = floor;
                if (requestRateFloor < floor) requestRateFloor = floor;
            }
            else
            {
                if (responseRate > 0 && responseRate < floor) responseRate = floor;
                if (responseRateFloor < floor) responseRateFloor = floor;
            }
        }

        // Master asks the doer, including commands with a receiver; the doer asks the receiver.
        // Resolve each side independently, but never accumulate bonuses from multiple participants or executions.
        ApplyFor(true, p.WillingnessMaster, Doer);
        ApplyFor(false, Doer, Receiver);
    }

    private void RollAttitude(ref int attitudeRate_pos, ref int attitudeRate_neg, ref Memory_Attitude attitude_begin, bool isDoerRole)
    {
        int diceroll = Dice(1, 100, 0);

        Memory_Attitude forcedAttitude = isDoerRole ? forcedAttitude_doer : forcedAttitude_receiver;

        if (epjson != null && epjson.participant_attitude != Memory_Attitude.None) attitude_begin = epjson.participant_attitude;
        else if (forcedAttitude != Memory_Attitude.None) attitude_begin = forcedAttitude;
        else if (diceroll >= (100 - attitudeRate_pos)) attitude_begin = Memory_Attitude.Like;
        else if (diceroll <= attitudeRate_neg) attitude_begin = Memory_Attitude.Dislike;
        else attitude_begin = Memory_Attitude.Neutral;
    }


    /// <summary>
    /// Logs kojo automatically
    /// </summary>
    bool CanSpeakKojo(Character_Trainable speaker)
    {
        if (speaker == null) return false;
        bool isPlayer = (speaker.SocialIdentity ?? speaker).RefID == 0;
        if (!isPlayer) return true;
        // Outside duels, Player (RefID 0) does not emit NPC command Kojo.
        if (speaker.RefID == 0) return false;
        // In a duel event, a Player duel copy emits Kojo if and only if the event's
        // narrative subject is the Player (e.g. a card targeting the Player).
        // When the narrative subject is an NPC, keep Kojo consistent with that NPC.
        var subject = p?.SourceEvent?.ResolveNarrativeSubject();
        return subject != null && (subject.SocialIdentity ?? subject).RefID == 0;
    }

    public List<KojoCollector> LogMessage_Kojo(MessageCollect m = null, Character_Relationship injectRel = null)
    {
        using var duelTiming = EraDuelTiming.Measure(EraDuelTiming.Phase.Kojo);
        if (m == null) m = this.job.m;
        List<KojoCollector> responses = new List<KojoCollector>();
        if (scr_System_CentralControl.current.LogPrefs.DLog_KojoEvents) Debug.Log("Kojo Message triggered for " + Doer.FirstName + ", tags: [" + String.Join("|", DoerSelfTag) + "] -> [" + String.Join("|", ReceiverTargetTag) + $"], epStatus [{Response}]");

        KojoCollector s3 = null, s4 = null;

        if (CanSpeakKojo(Doer))
        {
            if (response == Memory_Response.Refuse && refusalCausedByDoer)
            {
                // Doer declined; if someone else (master) issued the order, get the doer's
                // "refusing my master" reaction targeted at the master specifically.
                // If the doer is its own master (or there's no master), it's a self-initiated
                // decline with no one to target, so nothing is shown.
                if (Master != null && Master != Doer)
                {
                    var refuseMasterMessage = Doer.Relationships.GetKOJOMessage(true, this, m, Master, ResponseEntry.RefusalContext.DeclinedOrder);
                    if (refuseMasterMessage != null) responses.Add(refuseMasterMessage);
                }
            }
            else
            {
                var message = Doer.Relationships.GetKOJOMessage(true, this, m, injectRel == null ? null : injectRel.Target);
                if (message != null) responses.Add(message);
            }

            if (!p.MachinePossession && Doer.isSleeping && injectRel != null && injectRel.Owner == Doer)
            {
                s3 = Doer.Relationships.GetKOJOMessage("DisruptSleep", injectRel);
                //s3 = Doer.Relationships.GetKOJOMessage Doer.Relationships.Personality.GetKOJOMessage("DisruptSleep", injectRel);
                if (s3 != null)
                {
                    s3.collect.message = s3.collect.message.Replace("$epDescription$", FurnitureOccupancyUtility.CommandNameForKojo(Package));
                    responses.Add(s3);
                    if (scr_System_CentralControl.current.LogPrefs.DLog_KojoEvents) Debug.Log($"Kojo Message logged: [{s3.collect.message}]");
                }
            }
        }
        if (CanSpeakKojo(Receiver) && !(response == Memory_Response.Refuse && refusalCausedByDoer))
        {
            var refusalContext = response == Memory_Response.Refuse && !RefusalCausedByDoer && Receiver != Doer
                ? ResponseEntry.RefusalContext.ReceiverDeclined : ResponseEntry.RefusalContext.None;
            var message = Receiver.Relationships.GetKOJOMessage(false, this, m, injectRel == null ? null : injectRel.Target, refusalContext);
            if (message != null) responses.Add(message);
            if (Receiver.isSleeping)
            {
                var targetRel = Receiver != Doer ? Receiver.Relationships.FindRelationshipWith(Doer) : injectRel;
                if (targetRel != null && targetRel.Owner == Receiver)
                {
                    s4 = Receiver.Relationships.GetKOJOMessage("DisruptSleep", targetRel);
                    if (s4 != null)
                    {
                        s4.collect.message = s4.collect.message.Replace("$epDescription$", FurnitureOccupancyUtility.CommandNameForKojo(Package));
                        responses.Add(s4);
                        if (scr_System_CentralControl.current.LogPrefs.DLog_KojoEvents) Debug.Log($"Kojo Message logged: [{s4.collect.message}]");
                    }
                }
            }
        }
        return responses;
    }

    /// <summary>
    /// Logs kojo automatically
    /// </summary>
    /// <summary>
    /// A participant's reaction to a joiner: _Join when the join went through; when it failed _JoinFailed, or _Join
    /// where no _JoinFailed line exists (Docs/TextAuthoring/Plan_KojoTemplates.md §7.13 W2).
    /// </summary>
    KojoCollector JoinReaction(Character_Trainable speaker, Character_Trainable joiner, bool joined, MessageCollect m)
    {
        if (!joined)
        {
            var failed = new KojoCollector(speaker, targetCOM.ID, "_JoinFailed");
            failed.LoadEP(this, joiner);
            var mf = speaker.Relationships.GetKOJOMessage_Suffix(failed, m);
            if (mf != null) return mf;
        }
        var kol = new KojoCollector(speaker, targetCOM.ID, "_Join");
        kol.LoadEP(this, joiner);
        return speaker.Relationships.GetKOJOMessage_Suffix(kol, m);
    }

    /// <param name="joined">whether the join went through: participants react with _Join (failed: _JoinFailed, else
    /// _Join), the joiner says _Joined or _Join_Refused</param>
    public List<KojoCollector> LogMessage_Join(Character_Trainable injectChara, bool joined, List<int> reactedRefs,  MessageCollect m = null)
    {
        var joinerSuffix = joined ? "_Joined" : "_Join_Refused";
        if (m == null) m = this.job.m;
        var responses = new List<KojoCollector>();
        if (Doer.isTimeStopped) return responses;
        if (injectChara == null) return responses;

        var returnval = false;

        if (CanSpeakKojo(Doer) && Doer != injectChara && !reactedRefs.Contains(Doer.RefID))
        {
            //var rel = Doer.Relationships.FindRelationshipWith(injectChara);
            //else if (Receiver != null && Receiver != Doer) rel = Doer.Relationships.FindRelationshipWith(Receiver);
            //Doer.Relationships.GetKOJOMessage_Join(true, rightAlign, this, m, rel);
            var mm = JoinReaction(Doer, injectChara, joined, m);
            //var mm = Doer.Relationships.GetKOJOMessage_Suffix(targetCOM.tooltipID, "_Join", injectChara, m);
            //if (mm != null) m.messages_before.Add(mm.message);
            if (mm != null) responses.Add(mm);

            returnval = true;
            if (injectChara != scr_System_CampaignManager.current.Player) reactedRefs.Add(Doer.RefID);
        }
        if (CanSpeakKojo(Receiver) && Receiver != injectChara && !reactedRefs.Contains(Receiver.RefID))
        {
            if (returnval && scr_System_CampaignManager.current.shortenLogsPrint)
            {
                // dont do anything
            }
            else
            {
                //var rel = Receiver.Relationships.FindRelationshipWith(injectChara);
                //Receiver.Relationships.GetKOJOMessage_Join(false, rightAlign, this, m, rel);
                //var mm = Receiver.Relationships.GetKOJOMessage_Suffix(targetCOM.tooltipID, "_Join", injectChara, m);
                //if (mm != null) m.messages_before.Add(mm.message);
                // the receiver's own personality (Doer's spoke from the doer's personality and returned null for a player doer)
                var mm = JoinReaction(Receiver, injectChara, joined, m);
                if (mm != null) responses.Add(mm);

                returnval = true;
                if (injectChara != scr_System_CampaignManager.current.Player) reactedRefs.Add(Receiver.RefID);
            }
        }

        if (returnval && !Package.actorRefs.Contains(scr_System_CampaignManager.current.Player.RefID))
        {   // if contains playerref, then player join event already printed _joined kojo
            if (CanSpeakKojo(Doer) && Doer != injectChara)
            {
                var kol = new KojoCollector(injectChara, targetCOM.ID, joinerSuffix);
                kol.LoadEP(this, Doer);
                var mm = injectChara.Relationships.GetKOJOMessage_Suffix(kol, m);
                if (mm != null) responses.Add(mm);



                //Character_Relationship rel = injectChara.Relationships.FindRelationshipWith(Doer);
                //injectChara.Relationships.GetKOJOMessage_Suffix( "_Joined", rightAlign, this, m, rel);
                //var mm = injectChara.Relationships.GetKOJOMessage_Suffix(targetCOM.tooltipID, "_Joined", Doer, m);
                //if (mm != null) m.messages_before.Add(mm.message);
            }
            else if (CanSpeakKojo(Receiver) && Receiver != injectChara && Receiver != Doer)
            {
               // Character_Relationship rel = injectChara.Relationships.FindRelationshipWith(Receiver);
               // injectChara.Relationships.GetKOJOMessage_Suffix("_Joined", rightAlign, this, m, rel);
                //var mm = injectChara.Relationships.GetKOJOMessage_Suffix(targetCOM.tooltipID, "_Joined", Receiver, m);
                //if (mm != null) m.messages_before.Add(mm.message);
                
                var kol = new KojoCollector(injectChara, targetCOM.ID, joinerSuffix);
                kol.LoadEP(this, Receiver);
                var mm = injectChara.Relationships.GetKOJOMessage_Suffix(kol, m);
                if (mm != null) responses.Add(mm);


            }
        }
        return responses;
    }

    /// <summary>
    /// Logs kojo automatically
    /// </summary>
    public List<KojoCollector> LogMessage_Begin(MessageCollect m = null, Character_Trainable injectChara = null, Character_Trainable injectFallback = null)
    {
        if (m == null) m = this.job.m;
        List<KojoCollector> results = new List<KojoCollector>();
        if (Doer.isTimeStopped) return results;

        if (CanSpeakKojo(Doer))
        {
            if (injectChara != null && Doer != injectChara)
            {
                var message = Doer.Relationships.GetKOJOMessage_Suffix("_Begin", this, injectChara);
                if (message != null) results.Add(message);

            }
            else if (Receiver != null && Receiver != Doer)
            {
                var message = Doer.Relationships.GetKOJOMessage_Suffix("_Begin", this, Receiver);
                if (message != null) results.Add(message);
            }
            else if (injectFallback != null && Doer != injectFallback)
            {
                var message = Doer.Relationships.GetKOJOMessage_Suffix("_Begin", this, injectFallback);
                if (message != null) results.Add(message);
            }
            else if (Receiver == null && job is Job_Sex_Group)
            {
                // a solo act in a sex scene (masturbation) with no one to speak to: its own begin kojo, the doer as its own
                // target as LogMessage_Kojo does (GetKOJOMessage) - that is what matches requireSelfOnly; no target would
                // also match the partner variants ($target$ = null). Sex jobs only - other solo acts (resting, sleeping...)
                // keep printing no begin kojo
                var message = Doer.Relationships.GetKOJOMessage_Suffix("_Begin", this, Doer);
                if (message != null) results.Add(message);
            }

        }
        if (CanSpeakKojo(Receiver))
        {
            if (injectChara != null && Receiver != injectChara) 
            {
                var message = Receiver.Relationships.GetKOJOMessage_Suffix("_Begin", this, injectChara);
                if (message != null) results.Add(message);
            }
            else if (Receiver != Doer)
            {
                var message = Receiver.Relationships.GetKOJOMessage_Suffix("_Begin", this, Doer);
                if (message != null) results.Add(message);
            }
            else if (injectFallback != null && Receiver != injectFallback)
            {
                var message = Receiver.Relationships.GetKOJOMessage_Suffix("_Begin", this, injectFallback);
                if (message != null) results.Add(message);

            }
        }
        return results;
    }

    /// <summary>
    /// Logs kojo automatically
    /// </summary>
    public List<KojoCollector> LogMessage_Ongoing(MessageCollect m = null, Character_Trainable injectChara = null)
    {
        if (m == null) m = this.job.m;
        //List<Character_Trainable> actors, string s
        //.Actors, ep.Description_Ongoing
        List<KojoCollector> results = new List<KojoCollector>();
        if (Doer.isTimeStopped) return results;

        if (CanSpeakKojo(Doer))
        {
            /*
            Character_Relationship rel = null;

            if (injectChara != null && Doer != injectChara) rel = Doer.Relationships.FindRelationshipWith(injectChara);
            else if (Receiver != null && Receiver != Doer) rel = Doer.Relationships.FindRelationshipWith(Receiver);

            Doer.Relationships.GetKOJOMessage_Ongoing(rightAlign, true, this, m, rel);*/

            if (injectChara != null && Doer != injectChara)
            {
                var message = Doer.Relationships.GetKOJOMessage_Suffix("_Ongoing", this, injectChara);
                if (message != null) results.Add(message);
                /*
                 * 
        if (message != null && message.message.Length > 0)
        {
            if (ep.targetCOM != null) message.message = ep.targetCOM.Replace(message.message);
            m.messages_after.Add(rightAlign ? $"<align=\"right\">{message.message}</align>" : message.message);
            if (scr_System_CentralControl.current.LogPrefs.DLog_KojoEvents) Debug.Log($"Kojo Message logged: [{message.message} | {String.Join(" ", message.portraitTags)}");
            return true;
        }
                 
                 */
            }
            else if (Receiver != null && Receiver != Doer)
            {
                var message = Doer.Relationships.GetKOJOMessage_Suffix("_Ongoing", this, Receiver);
                if (message != null) results.Add(message);
            }
        }
        if (CanSpeakKojo(Receiver))
        {
            /*
            Character_Relationship rel = null;

            if (injectChara != null && Receiver != injectChara) rel = Receiver.Relationships.FindRelationshipWith(injectChara);
            else if (Receiver != Doer) rel = Receiver.Relationships.FindRelationshipWith(Doer);

            Receiver.Relationships.GetKOJOMessage_Ongoing(rightAlign, false, this, m, rel);
            */

            if (injectChara != null && Receiver != injectChara)
            {
                var message = Receiver.Relationships.GetKOJOMessage_Suffix("_Ongoing", this, injectChara);
                if (message != null) results.Add(message);
            }
            else if (Receiver != Doer)
            {
                var message = Receiver.Relationships.GetKOJOMessage_Suffix("_Ongoing", this, Doer);
                if (message != null) results.Add(message);
            }
        }
        return results;
    }

    /// <summary>
    /// This one should be allowed to repeat on every player command input, so there is less check
    /// </summary>
    /// <param name="ep"></param>
    public string LogMessage_Begin_Ongoing(MessageCollect m = null)
    {
        if (m == null) m = this.job.m;
        if (Doer.isTimeStopped) return "";

        var s1 = $"{Description_Ongoing}";
        if (s1.Length > 0)
        {
            return s1;
        }
        return "";
    }

    /// <summary>
    /// Logs kojo automatically
    /// </summary>
    public List<KojoCollector> LogMessage_Climax(MessageCollect m = null)
    {
        if (m == null) m = this.job.m;
        var results = new List<KojoCollector>();

        if (CanSpeakKojo(Doer) && Doer.ClimaxedThisRound)
        {
            var kol = new KojoCollector(Doer, this.targetCOM.ID, "_Climax");
            kol.LoadEP(this, this.Receiver != null ? this.Receiver : this.Doer);
            var msg = Doer.Relationships.GetKOJOMessage_Suffix(kol, m);

            //if (ep.targetCOM != null) message2.message = ep.targetCOM.Replace(message2.message);
            if (msg != null) results.Add(msg);
            //Doer.Relationships.GetKOJOMessage_Climax(true, this, m);
        }
        if (CanSpeakKojo(Receiver) && Receiver.ClimaxedThisRound)
        {
            var kol = new KojoCollector(Receiver, this.targetCOM.ID, "_Climax");
            kol.LoadEP(this, this.Doer != null ? this.Doer : this.Receiver);
            var msg = Receiver.Relationships.GetKOJOMessage_Suffix(kol, m);
            if (msg != null) results.Add(msg);

            // Receiver.Relationships.GetKOJOMessage_Climax(false, this, m);
        }
        return results;
    }


    public string LogMessage_Begin_Refuse(bool rightAlign = false, MessageCollect m = null)
    {
        if (m == null) m = this.job.m;
        if (Doer.isTimeStopped) return "";
        if (response >= Memory_Response.Accept) return "";
        if (Doer != null)
        {
            var s = this.job.ep_refuse;
            if (Receiver != null && !refusalCausedByDoer) s = s.Replace("$self$", Receiver.FirstName);
            else s = s.Replace("$self$", Doer.FirstName);

            if (this.Package.targetCOM != null && this.Package.COMVariantID >= 0) s = s.Replace("$comdesc$", this.Package.DisplayName);
            else
            {
                Debug.LogError($"error targetcom null? {this.Package.targetCOM == null} variantID < 0 {this.Package.COMVariantID}");
            }

            if (s.Length > 0)
            {
                return s;
            }
        }
        return "";
    }


    public string LogMessage_Begin_Abort(bool rightAlign = false, MessageCollect m = null)
    {
        if (m == null) m = this.job.m;
        if (Doer.isTimeStopped) return "";

        var s = Description_Remove;
        if (s.Length > 0)
        {
            return s;
        }
        return "";
    }

    //public Tuple<int, string> MessagesOngoing { get { return messages_ongoing.Count > 0 ? String.Join("\n", messages_ongoing) : ""; } }


    public string LogMessage_After(bool rightAlign = false, MessageCollect m = null)
    {

        return "";

    }

    /// <summary>
    /// `&lt;COM&gt;_After` kojo of an accepted EP (ActionPackage.LogMessage_AfterKojo): doer and receiver each speak once.
    /// Skipped without a lookup when the speaker's personality has no _After entry for the command.
    /// </summary>
    public List<KojoCollector> LogMessage_AfterKojo(MessageCollect m)
    {
        using var duelTiming = EraDuelTiming.Measure(EraDuelTiming.Phase.AfterKojo);
        var responses = new List<KojoCollector>();
        if (targetCOM == null || Response < Memory_Response.Accept) return responses;

        if (CanSpeakKojo(Doer) && RelationshipManager.CanQueryKojo(Doer) &&
            (p.MachinePossession ? p.MachineVoice : Doer.Relationships.Personality)?.HasCommandKojo(targetCOM, VariantID, "_After") == true)
        {
            var kol = new KojoCollector(Doer, targetCOM.ID, "_After");
            kol.LoadEP(this, Receiver != null ? Receiver : Doer);
            var msg = Doer.Relationships.GetKOJOMessage_Suffix(kol, m);
            if (msg != null) responses.Add(msg);
        }
        if (CanSpeakKojo(Receiver) && Receiver != Doer && RelationshipManager.CanQueryKojo(Receiver) &&
            Receiver.Relationships.Personality.HasCommandKojo(targetCOM, VariantID, "_After"))
        {
            var kol = new KojoCollector(Receiver, targetCOM.ID, "_After");
            kol.LoadEP(this, Doer);
            var msg = Receiver.Relationships.GetKOJOMessage_Suffix(kol, m);
            if (msg != null) responses.Add(msg);
        }
        return responses;
    }


    //// SEX COM STUFF
    ///
    private void Fuck_2(MessageCollect m,Job job, Character_Trainable doer, COM com, Character_Trainable receiver, bool isForce, Memory_Response _response)
    {
        int variantID = this.VariantID;
        //int variantID = com.GetValidVariant(doer.RefID, (receiver == null || receiver.RefID == doer.RefID) ? -1 : receiver.RefID);

        //string s2 = "DoSexInteraction: Character [" + doerRef + "] do sex [" + com.DisplayName(variantID) + "] to [" + receiverRef + "]!\n" + s;

        string s = (doer.RefID == 0 ? "" : doer.FirstName + " - ") + com.DisplayName(variantID) + " " + (isForce ? "HC" : "") + " ";

        Character_Trainable target = (receiver == null || receiver.RefID == 0) ? doer : receiver;

        //m.AddHeader(s);


        if (_response >= Memory_Response.Accept)
        {
            //if (doer != receiver) receiver.AddSexLogOngoing(doer.RefID, receiver.RefID, com.ID, 1);
            // if doing to self then always accept. 

            List<BodyInternal_Instance> receiverList = new List<BodyInternal_Instance>();
            List<BodyInternal_Instance> doerList = new List<BodyInternal_Instance>();

            injectedReceiverTags.AddRange(com.requirements.requirement.req_Doers.BodyTags);
            injectedReceiverTags.AddRange(com.variants[variantID].requirements.requirement.req_Doers.BodyTags);
            Utility.DistinctInPlace(injectedReceiverTags);

            injectedDoerTags.AddRange(com.requirements.requirement.req_Receivers.BodyTags);
            injectedDoerTags.AddRange(com.variants[variantID].requirements.requirement.req_Receivers.BodyTags);
            Utility.DistinctInPlace(injectedDoerTags);

            InvalidateTagCache();
            stimulationBaseDoerTags = new List<string>(DoerSelfTag);
            stimulationBaseReceiverTags = new List<string>(ReceiverSelfTag);

            if (Fuck_3(m, true, true, doer, doerInternal, receiverInternal, com, variantID, isForce, true)) { }
            else if (Fuck_3(m, true, false, receiver, receiverInternal, doerInternal, com, variantID, isForce, false)) { }
            else if (Fuck_3(m, false, true, doer, doerInternal, receiverInternal, com, variantID, isForce, true)) { }
            else Debug.LogError("com " + com.displayName + " not executed due to not finding required bodypart");

            // body traces / liquids the touching organs leave on each other (Plan_BodyTraces.md), replaces strongLeavesSecretion
            LeaveContactTraces(com, isForce);
        }
        else
        {
            Debug.Log("com " + com.displayName + " not executed due to refusal, removed from job queue.");
            if (job != null) job.NotifyRefusal(com, receiver.RefID);
        }
    }
    public bool disabled = false;
    public string bodypart_doer = "", bodypart_receiver = "";
    /// <summary>Locked Item_Instance RefID for a COM_SexToy act (-1 for ordinary acts). Omitted from saves when -1.</summary>
    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    [System.ComponentModel.DefaultValue(-1)]
    public int sexToyItemRef = -1;
    BodyInternal_Instance _doerInternal = null, _receiverInternal = null;
    // Rendering text must not roll another part or attach an item via the lazy getters.
    internal BodyInternal_Instance SelectedActOrgan(bool doer) => doer ? _doerInternal : _receiverInternal;
    [JsonIgnore]
    public BodyInternal_Instance doerInternal
    { get
        {
            if (_doerInternal == null && targetCOM is COM_SexToy toy && toy.toyActsAsDoer && sexToyItemRef >= 0)
            {
                var art = scr_System_CampaignManager.current?.FindItemInstanceByID(sexToyItemRef)?.Comp_BodyInternal?.GetOrCreateInternal(sexToyItemRef);
                if (art != null) { art.AttachToOwner(Doer, sexToyItemRef); _doerInternal = art; }
            }
            if (_doerInternal == null && bodypart_doer != "" && targetCOM != null)
            {
                var rand = Doer.Body.GetRandomPartWithBaseID(bodypart_doer);
                _doerInternal = rand == null ? null : rand.GetRandInternalWithTagsLoose(targetCOM.GetDoerActTags());
            }
            return _doerInternal;
        }
        set
        {
            //Debug.LogError($"Setting Doerinternal to {(value == null? "null" : value.Parent.Base.DisplayName)}");
            _doerInternal = value;
            bodypart_doer = value?.Parent?.Base?.ID ?? "";
        }
    }
    [JsonIgnore]
    public BodyInternal_Instance receiverInternal
    {
        get
        {
            if (_receiverInternal == null && targetCOM is COM_SexToy toy && !toy.toyActsAsDoer && sexToyItemRef >= 0)
            {
                var art = scr_System_CampaignManager.current?.FindItemInstanceByID(sexToyItemRef)?.Comp_BodyInternal?.GetOrCreateInternal(sexToyItemRef);
                if (art != null) { art.AttachToOwner(Receiver ?? Doer, sexToyItemRef); _receiverInternal = art; }
            }
            if (_receiverInternal == null && bodypart_receiver != "" && targetCOM != null)
            {
                var rand = (Receiver == null ? Doer : Receiver).Body.GetRandomPartWithBaseID(bodypart_receiver);
                _receiverInternal = rand == null ? null : rand.GetRandInternalWithTagsLoose(targetCOM.GetReceiverActTags(IsStrongAct));
            }
            return _receiverInternal;
        }
        set
        {
            _receiverInternal = value;
            bodypart_receiver = value?.Parent?.Base?.ID ?? "";
        }
    }

    /// <summary>
    /// A COM with per-mode receiver organs (COM.receiverActTags, eg. oral_V clit / strong vagina) re-picks the receiver organ
    /// when the one picked earlier doesn't fit this round's mode (the act turned strong, or was restored from a save).
    /// </summary>
    void EnsureReceiverActPart()
    {
        if (targetCOM == null || !targetCOM.HasReceiverActTags || response < Memory_Response.Accept) return;
        var tags = targetCOM.GetReceiverActTags(IsStrongAct);
        var current = receiverInternal;
        if (current != null && current.hasAnyTag(tags)) return;
        var pick = Utility.GetRandomElement((Receiver == null ? Doer : Receiver).Body.GetInternalsWithTags(tags));
        if (pick != null) receiverInternal = pick;
    }

    /// <summary> Set by Execute when this pair's own sex DC failed (ActionPackage.RollPairDC). </summary>
    [JsonIgnore] bool pairDCFailed = false;

    /// <summary>
    /// Each side's self tags snapshotted by Fuck_2 before any organ is stimulated. Every organ stimulated by Penetrate
    /// (penetrated organ, connected external part, deeper organ) starts its own tag list from this, so one organ's tags
    /// (eg. vagina's chara_status_sex_V) can't leak into the next organ's experience (clit, womb).
    /// </summary>
    [JsonIgnore] List<string> stimulationBaseDoerTags = null, stimulationBaseReceiverTags = null;
    List<string> OrganStimulationTags(bool receiverSide)
    {
        var baseline = receiverSide ? stimulationBaseReceiverTags : stimulationBaseDoerTags;
        return new List<string>(baseline ?? (receiverSide ? ReceiverSelfTag : DoerSelfTag));
    }
    /// <summary> Still accumulates an organ's tags into the shared self tags, which memories/kojo built later this round read. </summary>
    void MergeStimulationTags(bool receiverSide, List<string> tags)
    {
        var shared = receiverSide ? ReceiverSelfTag : DoerSelfTag;
        foreach (var tag in tags) if (!shared.Contains(tag)) shared.Add(tag);
    }

    /// <summary>
    /// The penetration the picked parts form, in Fuck_2's order: doer penetrating receiver first, else receiver penetrating doer.
    /// </summary>
    public bool TryGetPenetration(out BodyInternal_Instance penetrator, out BodyInternal_Instance penetrated)
    {
        penetrator = null;
        penetrated = null;
        var d = doerInternal;
        var r = receiverInternal;
        if (d == null || r == null) return false;
        var itemSex = p as ActionPackage_ItemSex;
        if (d.canFuck && r.canBePenetrated && (!r.IsOccupiedByEquipment || (itemSex != null && itemSex.ExemptsOccupiedOrgan(r)))) { penetrator = d; penetrated = r; return true; }
        if (r.canFuck && d.canBePenetrated && (!d.IsOccupiedByEquipment || (itemSex != null && itemSex.ExemptsOccupiedOrgan(d)))) { penetrator = r; penetrated = d; return true; }
        return false;
    }

    void AddCoercionExperienceTags()
    {
        if (Doer == null || targetCOM == null) return;
        if (Receiver == null || Doer == Receiver)
        {
            if (DoerSelfTag.Contains("raped") && !DoerSelfTag.Contains("experience_raped_penile") && !DoerSelfTag.Contains("experience_raped_nonpenile"))
            {
                extraDoerTags.Add("experience_raped_nonpenile");
                InvalidateTagCache();
            }
            return;
        }

        // Classify the executed act, not the COM positions: either side can be coerced or be the perpetrator.
        bool penileInsertion = (targetCOM.comTags.Contains("penetration")
            || (targetCOM.ParentCOM != null && targetCOM.ParentCOM.comTags.Contains("penetration")))
            && TryGetPenetration(out var penetrator, out _) && penetrator.hasTag("penis");
        foreach (bool isDoer in new[] { true, false })
        {
            var selfTags = isDoer ? DoerSelfTag : ReceiverSelfTag;
            string role = selfTags.Contains("raped") ? "raped" : selfTags.Contains("rape") ? "rape" : null;
            if (role == null) continue;
            var tags = isDoer ? extraDoerTags : extraReceiverTags;
            string expTag = $"experience_{role}_{(penileInsertion ? "penile" : "nonpenile")}";
            if (!tags.Contains(expTag)) tags.Add(expTag);
        }
        InvalidateTagCache();
    }

    /// <summary>
    /// Signed DC modifier from the penetrated organ's EffectiveLubrication, per its definition's lubricationDC fields.
    /// False when the parts form no penetration, the organ needs no lubrication or has no authored curve.
    /// </summary>
    public bool TryGetLubricationDCMod(out int value, out BodyInternal_Instance penetrated)
    {
        value = 0;
        if (!TryGetPenetration(out var penetrator, out penetrated)) return false;
        return penetrated.TryGetLubricationDCModifier(out value, penetrator != null ? penetrator.SurfaceLiquidAmount : 0f);
    }

    /// <summary>
    /// TryGetLubricationDCMod before the act's organs are picked (they are chosen at acceptance): each side's chosen organ,
    /// else its first free candidate (ActOrganCandidates, PickActOrgan's free-first rule). Toy and item acts only once
    /// picked. For previews: the command tooltip and the night-assault lube gate (Docs/SleepSex/Plan_NightAssaultEvent.md).
    /// </summary>
    public bool TryPreviewLubricationDCMod(out int value, out BodyInternal_Instance penetrated)
    {
        value = 0;
        penetrated = null;
        if (doerInternal != null && receiverInternal != null) return TryGetLubricationDCMod(out value, out penetrated);
        if (targetCOM == null || Doer == null || p is ActionPackage_ItemSex || targetCOM is COM_SexToy) return false;
        var d = doerInternal ?? FirstFreeActOrgan(true);
        var r = receiverInternal ?? FirstFreeActOrgan(false);
        if (d == null || r == null || d == r) return false;
        BodyInternal_Instance penetrator;
        if (d.canFuck && r.canBePenetrated) { penetrator = d; penetrated = r; }
        else if (r.canFuck && d.canBePenetrated) { penetrator = r; penetrated = d; }
        else return false;
        return penetrated.TryGetLubricationDCModifier(out value, penetrator.SurfaceLiquidAmount);
    }

    /// <summary>
    /// Failed pair DC on a penetration: the penetrated receiver's relationship toward the penetrator declines - Fear when
    /// the act is non-consensual or their sex pain is already fear-level (pain_fear tag), else Badwill. A penetrated doer
    /// only takes the extra pain (Penetrate).
    /// </summary>
    void ApplyFailedPenetrationRelationship(MessageCollect m)
    {
        if (!TryGetPenetration(out var penetrator, out var penetrated)) return;
        var victim = penetrated.Owner;
        var other = penetrator.Owner;
        if (victim == null || other == null || victim == other || victim != Receiver || !victim.canAct) return;
        var rel = victim.Relationships.FindRelationshipWith(other);
        if (rel == null) return;
        int amount = penetrated.Base.failedDCRelationshipDecline;
        if (amount <= 0) return;
        bool nonConsensual = Package.isForced || (Package is ActionPackage_Sex sex && sex.UsesForcedSexSelection)
            || ReceiverSelfTag.Contains("raped") || !hasPermission || (targetCOM.isSexCOM && !rel.HasPermission_Intimacy_High());
        bool fearPain = victim.Stats.FindStatusByExactID("chara_status_pain_sex")?.Tags?.Contains("pain_fear") ?? false;
        ModRelationshipResult(m, rel, nonConsensual || fearPain ? RelationshipScoreType.Fear : RelationshipScoreType.Badwill, amount);
    }

    [JsonIgnore]
    public AP_Status APStatus
    {
        get
        {
            return this.Package.internalState;
        }
    }




    /// <summary>
    /// All variables are nullable
    /// </summary>
    /// <param name="fucker"></param>
    /// <param name="fucked"></param>
    /// <param name="com"></param>
    /// <returns></returns>
    protected float GetCOMStrength(BodyInternal_Instance fucker, BodyInternal_Instance fucked, COM com, bool isforce)
    {
        float fuckerMOD = fucker == null || fucker.SensitivitySkill == null ? 0 : fucker.SensitivitySkill.GetSkillLevel * 0.2f;
        float fuckedMOD = fucked == null || fucked.SensitivitySkill == null ? 0 : fucked.SensitivitySkill.GetSkillLevel * 0.2f;

        if (p != null && p.devicePulseStrength > 0f) return p.devicePulseStrength + fuckedMOD;
        float value = 5 + fuckerMOD + fuckedMOD;
        if (isforce) value *= 1.2f;
        return value;
    }

    private bool Fuck_3(MessageCollect m,bool penetrateOnly ,bool isReceiverFucked, Character_Trainable fucker, BodyInternal_Instance internal_fucker, BodyInternal_Instance internal_fucked, COM com, int variantID, bool isForce, bool logMessage)
    {
        bool log = scr_System_CentralControl.current.LogPrefs.DLog_Training;
        string fuckerName = "fucker["+(fucker == null ? "null" : fucker.FirstName)+"] " + "internal["+(internal_fucker == null?"null":internal_fucker.DisplayName)+"]";
        string fuckedName = "fucked["+(internal_fucked == null || internal_fucked .Owner == null ? "null" : internal_fucked.Owner.FirstName) +"] " + "internal["+(internal_fucked == null?"null": internal_fucked.DisplayName)+"]";

        // external might not increase sensitivity, whereas internal will increase
        // meaning = external fuck internal, get internal kojo

        int fuckerPleasure = 0;
        int fuckedPleasure = 0;
        float baseStrength = GetCOMStrength(internal_fucker, internal_fucked, com, isForce);

        // list to prevent infinite loop.
        List<BodyInternal_Instance> history = new List<BodyInternal_Instance>();

        // only a command tagged "penetration" penetrates: the organs alone (any penis on a mouth / nipple) used to make
        // licking balls, paizuri and the condom mouth command penetrate too - the rest only stimulate both organs
        bool penetrates = com.comTags.Contains("penetration") || (com.ParentCOM != null && com.ParentCOM.comTags.Contains("penetration"));
        var itemSex = p as ActionPackage_ItemSex;
        if (penetrates && internal_fucker != null && internal_fucked != null && internal_fucker.canFuck && internal_fucked.canBePenetrated && (!internal_fucked.IsOccupiedByEquipment || (itemSex != null && itemSex.ExemptsOccupiedOrgan(internal_fucked))))
        {
            if (log) Debug.Log("Fuck_3 " + fuckerName + " fucking " + fuckedName);
            history.Add(internal_fucked);
            Penetrate(m,baseStrength, isReceiverFucked, ref history, ref fuckerPleasure, ref fuckedPleasure, internal_fucker, internal_fucked, isForce, 0);
        }
        else
        {
            if (penetrateOnly) return false;
            if (log) Debug.Log("Fuck_3 " + fuckerName + " fucking " + fuckedName);
            List<string> newlist1 = isReceiverFucked ? ReceiverSelfTag : DoerSelfTag;
            List<string> newlist2 = isReceiverFucked ? DoerSelfTag : ReceiverSelfTag;

            // a worn strap-on on either side (licked, stroked) is felt by its wearer instead (StimulateWearer)
            if (internal_fucked != null && internal_fucked.canBeStimulated) Stimulate(m,isReceiverFucked ? false : true, ref newlist1, targetCOM, VariantID, ref fuckedPleasure, internal_fucked, fucker, baseStrength, internal_fucker);
            else if (internal_fucked != null && internal_fucked.IsArtificial && StimulateWearer(m, !isReceiverFucked, ref fuckedPleasure, internal_fucked, internal_fucker, fucker, baseStrength, false)) { }
            else UtilityEX.CheckExperienceGainNoStimulate(Receiver, 1, false, ReceiverSelfTag, DoerTargetTag, m.exp);

            // no organ on the other side (a command without that side's BodyTags): the other actor is still the source
            var fuckedOwner = internal_fucked != null ? internal_fucked.Owner : (isReceiverFucked ? (Receiver ?? Doer) : Doer);
            if (internal_fucker != null && internal_fucker.canBeStimulated) Stimulate(m,isReceiverFucked ? true : false, ref newlist2, targetCOM, VariantID, ref fuckerPleasure, internal_fucker, fuckedOwner, baseStrength, internal_fucked);
            else if (internal_fucker != null && internal_fucker.IsArtificial && StimulateWearer(m, isReceiverFucked, ref fuckerPleasure, internal_fucker, internal_fucked, fuckedOwner, baseStrength, false)) { }
            else UtilityEX.CheckExperienceGainNoStimulate(Doer, 1, true, DoerSelfTag, ReceiverTargetTag, m.exp);
        }

        //Memory_Attitude fucked_att = (Memory_Attitude)Math.Max((int)Memory_Attitude.Hate, Math.Min((int)Memory_Attitude.Love, (int)attitude_receiver + (int)(fuckedPleasure / 5)));
        //Memory_Attitude fucker_att = (Memory_Attitude)Math.Max((int)Memory_Attitude.Hate, Math.Min((int)Memory_Attitude.Love, (int)attitude_doer + (int)(fuckerPleasure / 5)));
        //DoerAttitude = fucker == Doer ? fucker_att : fucked_att;
        //ReceiverAttitude = internal_fucked.Owner == Receiver ? fucked_att : fucker_att;

        if (DoerAttitude != Memory_Attitude.None) Doer.Memory.AddEntry(this);
        if (ReceiverAttitude != Memory_Attitude.None && Receiver != null && Receiver != Doer) Receiver.Memory.AddEntry(this);

        //if (fucked_att != Memory_Attitude.None && logMessage) internal_fucked.Owner.Memory.AddEntry(this);
        //internal_fucked.Owner.Memory.AddEntry_COM(ReceiverSelfTag, DoerTargetTag, fucker.RefID, com, VariantID, false, null, internal_fucked.Owner.canAct ? Memory_Response.Success : Memory_Response.Accept, fucked_att, internal_fucked.Owner.Stats.MemoryLength, Master == null ? -1 : Master.RefID);


        //if (fucker != null && fucker_att != Memory_Attitude.None && logMessage) fucker.Memory.AddEntry_COM(DoerSelfTag, ReceiverTargetTag, internal_fucked.Owner.RefID, com, VariantID, true, null, fucker.canAct ? Memory_Response.Success : Memory_Response.Accept, fucker_att, fucker.Stats.MemoryLength, Master == null ? -1 : Master.RefID);

        if (log) Debug.Log("Fuck_3 final interaction result fuckerPleasure["+fuckerPleasure+"] initA["+attitude_doer.ToString()+"] fuckedPleasure["+fuckedPleasure+ "] initA["+attitude_receiver.ToString()+"]");
        //attitude_receiver = fucked_att;
        //attitude_doer = fucker_att;
        return true;
    }

    private void Penetrate(MessageCollect m,float baseStrength,  bool isReceiverFucked, ref List<BodyInternal_Instance> history, ref int fuckerPleasure, ref int fuckedPleasure, BodyInternal_Instance fucker, BodyInternal_Instance fucked, bool isForce = false, float fuckerDepthReduction = 0, float extraPain = 0)
    {
        List<string> s = new List<string>();

        s.Add(fucker.DisplayName + " fucking " + fucked.DisplayName);
        /*
            s += "Fuck Transaction : \nFUCKER size[" + fucker.Rank_Size + " " + fucker.Size + "] " +
      "current[" + fucker.CurrentSize + " " + fucker.CurrentMaxSize + "] " +
      "depth[" + fucker.Rank_Depth + " " + fucker.Depth + "] current[" + fucker.CurrentDepth + "] " +
      "FUCKED size[" + fucked.Rank_Size + " " + fucked.Size + "] " +
      "current[" + fucked.CurrentSize + " " + fucked.CurrentMaxSize + "] " +
      "depth[" + fucked.Rank_Depth + " " + fucked.Depth + "] current[" + fucked.CurrentDepth + "]\n";
        */
        var fuckerTags = OrganStimulationTags(!isReceiverFucked);
        var fuckedTags = OrganStimulationTags(isReceiverFucked);
        fuckedTags.AddRange(fucked.Base.tags);
        fuckedTags.Add("penetration");

        float fuckerPl = 0, fuckedPl = 0, fuckerPn = 0, fuckedPn = 0, expansion = 0;
        // ??????Size????????????Size
        if (fucked.canBePenetrated)
        {
            if (fucker.CurrentSize > fucked.CurrentSize * 3)
            {
                // if size > size * 1.5 pain 

                var painMultiplier = Mathf.Clamp( fucker.CurrentSize / fucked.CurrentSize, 1, 10);

                fuckerPl = baseStrength * 1.2f;
                fuckedPl = baseStrength * 0.3f;  fuckedPn = baseStrength * painMultiplier;
                expansion = painMultiplier;
                s.Add("Fucker Size [" + fucker.CurrentSize + "] above 3 times currentSize [" + fucked.CurrentSize + $"] : response heavy pain, expanding\nFucker pl {fuckerPl} baseStr {baseStrength} mult {painMultiplier}");
            }
            else if (fucker.CurrentSize > fucked.CurrentSize * 1.25)
            {
                // if size > size * 1.5 pain 
                s.Add("Fucker Size [" + fucker.CurrentSize + "] above 1.25 times CurrentSizeExtended [" + fucked.CurrentSize + "] : response pain, expanding");
                fuckerPl = baseStrength * 1.2f;
                fuckedPl = baseStrength * 0.6f; fuckedPn = baseStrength * 0.5f;
                expansion = 1;

            }
            else if (fucker.CurrentSize >= fucked.CurrentSize * 0.8)
            {   // perfect match between size and extend
                s.Add("Fucker Size [" + fucker.CurrentSize + $"] between 0.8 and 1.25 [{fucked.CurrentSize}] current size, perfect match");
                fuckerPl = baseStrength * 1.6f;
                fuckedPl = baseStrength * 1.2f; 

            }
            else if (fucker.CurrentSize >= fucked.Size*0.8)
            {
                // else if size >= size pleasure
                s.Add("Fucker Size [" + fucker.CurrentSize + "] between 0.8 and 0.8Max Size [" + fucked.Size + "] : response satisfied");
                fuckerPl = baseStrength * 1.3f; ;
                fuckedPl = baseStrength;
            }
            else
            {
                // else less pleasure
                s.Add("Fucker Size [" + fucker.CurrentSize + "] smaller than 0.8 size [" + fucked.CurrentSize + "] : response less pleasure");
                fuckerPl = baseStrength * 1.0f;
                fuckedPl = baseStrength * 0.3f;
            }
        }
        else
        {
            fuckedPl = baseStrength;
            s.Add(fucked.DisplayName + " cannot be penetrated, skipping size check");
        }

        if (fucked.canBePenetrated && fucked.canContain)
        {
            float insertVol = fucker.ApproxVolume;
            float effectiveCap = fucked.EffectiveExpansionVolume;
            if (insertVol > 0f && effectiveCap > 0f)
            {
                float projectedVol = fucked.CurrentlyContained + insertVol;
                if (projectedVol > effectiveCap)
                {
                    float overflowRatio = (projectedVol - effectiveCap) / effectiveCap;
                    float painScale = fucked.Base != null && fucked.Base.volumePainScale > 0f ? fucked.Base.volumePainScale : 1.5f;
                    float volumePain = baseStrength * Mathf.Clamp(overflowRatio * painScale, 0.25f, 6f);
                    fuckedPn += volumePain;
                    expansion += Mathf.Clamp(overflowRatio * 2f, 0.25f, 4f);
                    s.Add($"Volume overflow: contained [{fucked.CurrentlyContained:F1}] + insert [{insertVol:F1}] = [{projectedVol:F1}] > effectiveCap [{effectiveCap:F1}] (ratio {overflowRatio:F2}) -> extra pain {volumePain:F2}");
                }
            }
        }

        float failedDCPain = 0;
        if (pairDCFailed && fucked.canBePenetrated)
        {
            // failed pair DC: the penetrator still gains (reduced) pleasure so climax stays reachable;
            // a penetrated doer gets extra pain once (a penetrated receiver's penalty is attitude + relationship instead).
            // Kept out of fuckedPn so strong penetration's connected-part stimulation below doesn't apply it again.
            fuckerPl *= Math.Max(0f, fucked.Base.failedDCPenetratorPleasureMult);
            if (!isReceiverFucked && history.Count <= 1) failedDCPain = baseStrength * Math.Max(0f, fucked.Base.failedDCPenetratedDoerPainMult);
            s.Add($"Failed DC: fucker pleasure x{fucked.Base.failedDCPenetratorPleasureMult}{(failedDCPain > 0 ? $", penetrated doer extra pain {failedDCPain}" : "")}");
        }


        bool fuckerStimulated = false;
        if (fucker.canBeStimulated)
        {
            Stimulate(m,isReceiverFucked ? true : false, ref fuckerTags, targetCOM, VariantID, ref fuckerPleasure, fucker, fucked.Owner, fuckerPl, fucked, fuckerPn, expansion);
            fuckerStimulated = true;
        }
        if (fucked.canBeStimulated) Stimulate(m,isReceiverFucked ? false : true, ref fuckedTags, targetCOM, VariantID, ref fuckedPleasure, fucked, fucker.Owner, fuckedPl, fucker, fuckedPn + failedDCPain + extraPain, expansion);
        else if (history.Count <= 1 && fucked.Owner != null && fucked.Owner != fucker.Owner)
            UtilityEX.CheckExperienceGainNoStimulate(fucked.Owner, 1, !isReceiverFucked, fuckedTags, isReceiverFucked ? DoerTargetTag : ReceiverTargetTag, m.exp);
        if (history.Count <= 1 && fucker.HasTraces && fucked.canContain && (!fucked.IsLiquidSealed || (p is ActionPackage_ItemSex itemSexLube && itemSexLube.ExemptsOccupiedOrgan(fucked))))
            TraceUtility.TransferSurfaceLiquidIntoOrgan(fucker, fucked, 0.5f);
        // Worn strap-on: the wearer feels it once per committed penetration round.
        if (fucker.IsArtificial && history.Count <= 1 && StimulateWearer(m, isReceiverFucked, ref fuckerPleasure, fucker, fucked, fucked.Owner, fuckerPl, true))
            fuckerStimulated = true;
        if (!fuckerStimulated && history.Count <= 1 && fucker.Owner != null)
            UtilityEX.CheckExperienceGainNoStimulate(fucker.Owner, 1, isReceiverFucked, fuckerTags, isReceiverFucked ? ReceiverTargetTag : DoerTargetTag, m.exp);
        MergeStimulationTags(!isReceiverFucked, fuckerTags);
        MergeStimulationTags(isReceiverFucked, fuckedTags);

        // ????????????
        
        if (isForce && fucked.canBePenetrated)
        {
            if (fucked.Base.tag_directionOut != "" && fucked.Base.tag_directionOut != "ext")
            {
                BodyInternal_Instance directionOut = fucked.Owner.Body.GetRandomInternalWithTag(fucked.Base.tag_directionOut);
                if (directionOut == null)
                {
                    Debug.LogError($"error directionOut {fucked.Base.tag_directionOut} null on {fucked.Owner.FirstName}");
                }
                else if (!history.Contains(directionOut))
                {
                    history.Add(directionOut);

                    if (directionOut.hasTag("external") && !directionOut.canBePenetrated && directionOut.canBeStimulated)
                    {
                        s.Add("Fucker stimulating external part [" + directionOut.DisplayName + "]");
                        var fuckedTags2 = OrganStimulationTags(isReceiverFucked);
                        fuckedTags2.AddRange(directionOut.Base.tags);
                        fuckedTags2.Add("penetration");
                        Stimulate(m,isReceiverFucked ? false : true, ref fuckedTags2, targetCOM, VariantID, ref fuckedPleasure, directionOut, fucker.Owner, fuckedPl, fucker, fuckedPn, expansion);
                        MergeStimulationTags(isReceiverFucked, fuckedTags2);
                    }else if (directionOut.canBePenetrated && fucker.CurrentDepth - fuckerDepthReduction >= fucked.CurrentDepth)
                    {
                        s.Add("Fucker Depth [" + (fucker.CurrentDepth - fuckerDepthReduction) + "] bigger than 1.25 depth [" + fucked.CurrentDepth + "]");
                        Penetrate(m,baseStrength, isReceiverFucked, ref history, ref fuckerPleasure, ref fuckedPleasure, fucker, directionOut, isForce, fucker.CurrentDepth - fuckerDepthReduction - fucked.CurrentDepth);
                    }
                    else
                    {
                        s.Add("Fucker Depth [" + (fucker.CurrentDepth - fuckerDepthReduction) + "] cannot penetrate target depth [" + fucked.CurrentDepth + "]");
                    }
                   
                }
            }

            if (fucked.Base.tag_directionIn != "" && fucked.Base.tag_directionIn != "ext")
            {
                BodyInternal_Instance directionIn = fucked.Owner.Body.GetRandomInternalWithTag(fucked.Base.tag_directionIn);
                if (directionIn == null)
                {
                    Debug.LogError($"error directionIn {fucked.Base.tag_directionIn} null on {fucked.Owner.FirstName}");
                }
                else if (!history.Contains(directionIn))
                {
                    history.Insert(0, directionIn);

                    if (directionIn.hasTag("external") && !directionIn.canBePenetrated && directionIn.canBeStimulated)
                    {
                        s.Add("Fucker stimulating external part [" + directionIn.DisplayName + "]");
                        var fuckedTags2 = OrganStimulationTags(isReceiverFucked);
                        fuckedTags2.AddRange(directionIn.Base.tags);
                        fuckedTags2.Add("penetration");
                        Stimulate(m,isReceiverFucked ? false : true, ref fuckedTags2, targetCOM, VariantID, ref fuckedPleasure, directionIn, fucker.Owner, fuckedPl, fucker, fuckedPn, expansion);
                        MergeStimulationTags(isReceiverFucked, fuckedTags2);
                    }
                    else if (directionIn.canBePenetrated && fucker.CurrentDepth - fuckerDepthReduction >= fucked.CurrentDepth)
                    {
                        s.Add("Fucker Depth [" + (fucker.CurrentDepth - fuckerDepthReduction) + "] bigger than 1.25 depth [" + fucked.CurrentDepth + "]");
                        Penetrate(m,baseStrength, isReceiverFucked, ref history, ref fuckerPleasure, ref fuckedPleasure, fucker, directionIn, isForce, fucker.CurrentDepth - fuckerDepthReduction - fucked.CurrentDepth);
                    }
                    else
                    {
                        s.Add("Fucker Depth [" + (fucker.CurrentDepth - fuckerDepthReduction) + "] cannot penetrate target  depth [" + fucked.CurrentDepth + "]");
                    }
                }
            }
        }
        else
        {
            s.Add(fucked.DisplayName + " cannot be penetrated or not force fucking, skipping depth check");
        }

        s.Add("Final Resolution :" + (fucker?.Owner == null ? "" : "Fucker " + fucker.Owner.FirstName + " pleasure [" + fucker.Owner.Stats.SexStimulation.Severity + "]") + " Fucked " + fucked.Owner.FirstName + " pleasure [" + fucked.Owner.Stats.SexStimulation.Severity + "]");
        if (scr_System_CentralControl.current.LogPrefs.DLog_Training) Debug.Log(String.Join("\n",s));

        //message.AddMessage(s);

    }


    protected void PenetrationFollowUp()
    {

    }

    public void ReEstablishParent(ActionPackage ap)
    {
        this.p = ap;
    }


    /// <summary>
    /// Ownertags collect info related to body, mainly whether it's receiver (add command specificatin to this) or doer (do not add)
    /// </summary>
    /// <param name="ownerTags"></param>
    /// <param name="com"></param>
    /// <param name="variantID"></param>
    /// <param name="pleasureTotal"></param>
    /// <param name="body"></param>
    /// <param name="source"></param>
    /// <param name="pleasure"></param>
    /// <param name="sourceBody"></param>
    /// <param name="pain"></param>
    /// <param name="expansion"></param>
    /// <summary>
    /// A worn strap-on (no sensitivity of its own) used in an act: its wearer feels it, at strength * wearerStimulationRatio -
    /// the organ the item occupies when penetrating (double strap-on, stimulatesWearerOrgan), and, for one that ejaculates
    /// (cumOrganBaseID), the wearer's organs of that organ base's sensitivity class (penis: C - the clit), whose climax
    /// makes it cum. The partner organ is logged on the strap-on so its load finds it (Character_Body.CheckClimaxCore).
    /// False (nothing done) for a handheld toy or a strap-on with neither.
    /// </summary>
    bool StimulateWearer(MessageCollect m, bool wearerIsDoer, ref int pleasureTotal, BodyInternal_Instance worn, BodyInternal_Instance partnerOrgan, Character_Trainable source, float strength, bool penetration)
    {
        var comp = worn.WornItemComp;
        if (comp == null) return false;
        var body = worn.Owner.Body;
        float wearerStrength = Math.Max(0f, strength * comp.WearerStimulationRatio);
        bool stimulated = false;

        if (penetration && comp.StimulatesWearerOrgan)
        {
            var occupied = body.GetInternalByEquipRef(worn.sourceItemRef);
            if (occupied != null && occupied.canBeStimulated)
            {
                StimulateWearerOrgan(m, wearerIsDoer, ref pleasureTotal, occupied, source, wearerStrength, penetration);
                stimulated = true;
            }
        }

        string cumClass = worn.CumSensitivityClass;
        if (cumClass != "")
        {
            var organs = body.Internals;
            for (int i = 0; i < organs.Count; i++)
            {
                var organ = organs[i];
                if (organ == null || organ.IsArtificial || !organ.canBeStimulated || organ.Base.sensitivityClassString != cumClass) continue;
                StimulateWearerOrgan(m, wearerIsDoer, ref pleasureTotal, organ, source, wearerStrength, penetration);
                stimulated = true;
            }
            if (partnerOrgan != null) worn.LogLastInteractedRef(partnerOrgan);
        }
        return stimulated;
    }

    void StimulateWearerOrgan(MessageCollect m, bool wearerIsDoer, ref int pleasureTotal, BodyInternal_Instance organ, Character_Trainable source, float strength, bool penetration)
    {
        var wearerTags = OrganStimulationTags(!wearerIsDoer);
        wearerTags.AddRange(organ.Base.tags);
        if (penetration) wearerTags.Add("penetration");
        Stimulate(m, wearerIsDoer, ref wearerTags, targetCOM, VariantID, ref pleasureTotal, organ, source, strength, null, 0, 0);
        MergeStimulationTags(!wearerIsDoer, wearerTags);
    }

    private void Stimulate(MessageCollect m,bool isDoer, ref List<string> ownerTags, COM com, int variantID, ref int pleasureTotal, BodyInternal_Instance body, Character_Trainable source, double pleasure, BodyInternal_Instance sourceBody = null, double pain = 0, float expansion = 0)
    {
        string debug = "Stimulating body part [" + body.DisplayName + "] from [" + body.Owner.FirstName + "], error ";
        /* pleasure will factor in sensitivity data
         * pleasure is not necessarily pleasure, its more like stimulation strength.
         * if not sensitive then stimulation might be bad.
         * 
         * pain will factor in pain sensitivity.
         * if sensitivity low or pain pleasure high then turn it into          
         */
        if (body == null)
        {
            debug += "body part null";
            Debug.Log(debug);
            return;
        }

        // extra doer organs (COM.doerExtraActTags, eg. breast_oral_P mouth + breast): the doer organ's stimulation is split
        // evenly among them, each organ applying its own sensitivity / experience to its share
        if (body == doerInternal && doerExtraInternals.Count > 0)
        {
            double share = 1.0 / (1 + doerExtraInternals.Count);
            pleasure *= share;
            pain *= share;
            expansion = (float)(expansion * share);
            foreach (var extra in doerExtraInternals)
            {
                if (extra == null || extra == body || !extra.canBeStimulated) continue;
                var extraTags = OrganStimulationTags(false);
                extraTags.AddRange(extra.Base.tags);
                Stimulate(m, isDoer, ref extraTags, com, variantID, ref pleasureTotal, extra, source, pleasure, sourceBody, pain, expansion);
                MergeStimulationTags(false, extraTags);
            }
        }

        // the organ's own worn-item modifiers (nipple ring...), before pain sensitivity / attitude scale them
        body.ApplyScopedStimulation(ref pleasure, ref pain);

        pain = Math.Clamp(pain, 0, 99);
        expansion = Math.Clamp(expansion, 0, 99);

        if (pain > 0)
        {
            float painSensitivity = body.Owner.Stats.HasStat("stats_derived_painSensitivity") ? body.Owner.Stats.GetStatValue("stats_derived_painSensitivity") : 1f;
            if (painSensitivity <= 0) pain = 0;
            else pain /= painSensitivity;
        }

        switch (isDoer ? this.attitude_doer : this.attitude_receiver)
        {
            case Memory_Attitude.Love:
                pleasure *= 1.5;
                pain *= 0.5f;
                expansion *= 0.5f;
                break;
            case Memory_Attitude.Like:
                pleasure *= 1.2;
                pain *= 0.8f;
                expansion *= 0.8f;
                break;
            case Memory_Attitude.Dislike:
                pleasure *= 0.5;
                pain *= 1.5f;
                expansion *= 1.2f;
                break;
            case Memory_Attitude.Hate:
                pleasure *= 0.2;
                pain *= 2f;
                expansion *= 1.5f;
                break;
        }


        //if (sourceBody != null) tags.AddRange(sourceBody.Base.tags);
        // the package's own keys ($name$ = the item used, $furniture$...) - the bare command name would leave them in the text
        string loggedComName = com.Replace(com.DisplayName(variantID));
        if (Package != null) loggedComName = Package.keyReplace(loggedComName);
        // The machine's tool has no character owner. A non-contact pulse has
        // neither an actor nor a contact surface to record as a first partner.
        if (source != null || sourceBody != null)
        {
            string name = source?.FirstName ?? sourceBody.DisplayName;
            logExps.Add(new DelayedExpLogging(body, source?.RefID ?? -1,
                sourceBody == null || source == null ? name : sourceBody.DisplayNameFull,
                com.ID, loggedComName, targetCOM.comTags, sourceBody?.Base.tags)
            { targetActorName = name, targetPartID = sourceBody?.baseID ?? "", comVariant = variantID });
        }

        bool saturated = false;
        if (com is COM_MadMachine { action: 10 })
        {
            // The laser tops up the final value after local modifiers and the
            // organ's pain deduction. Only the actual gain earns experience.
            float gap = COM_MadMachine.LaserGain(body.Owner.Stats, body.Sensitivity);
            saturated = gap <= 0;
            pleasure = saturated ? 0 : gap + 2 * pain;
        }

        var summaryStimulation = string.IsNullOrEmpty(body.Sensitivity) ? null : body.Owner.Stats.GetStatusByStringMatch(body.Sensitivity);
        float summaryPleasureBefore = summaryStimulation?.StoredSeverity ?? 0;
        float summaryPainBefore = body.Owner.Stats.GetStatusByStringMatch("chara_status_pain_sex")?.StoredSeverity ?? 0;
        double summaryGrossPleasure = pleasure; // the organ then subtracts pain from it (non-maso: pleasure -= pain * 2)
        if (!saturated) body.Stimulate(ref ownerTags, ref pleasureTotal,ref pleasure, ref pain);
        else
        {
            ownerTags.AddRange(body.Base.tags);
            ownerTags.Add(body.Sensitivity);
        }
        double summaryPainDeduction = Math.Max(0, summaryGrossPleasure - pleasure);

        if (sourceBody != null && (!sourceBody.IsArtificial || sourceBody.canContain)) body.LogLastInteractedRef(sourceBody);
        else if (scr_System_CentralControl.current.DLOG_NSFW.log_Cum && body.canFuck) Debug.Log($"[EP.Stimulate] {body.Owner?.FirstName}.{body.baseID} stimulated with sourceBody=NULL (no LogLastInteractedRef), source={source?.FirstName}");

        //pleasure -= (pain + expansion);
        var newTags = new List<string>(ownerTags);
        if (pleasure > 0 ) newTags.Add("has_pleasure");

        if (pain > 0)
        {   // check relationship add fear
            if (source != null && body.Owner.canAct)
            {
                var relation = body.Owner.Relationships.FindRelationshipWith(source);
                var attitude = body.Owner.GetCurrentAttitude();
                if (attitude != null && relation != null && attitude.GetObedienceMod(relation) > 0)
                {
                    ModRelationshipResult(m, relation, RelationshipScoreType.Fear, (int)pain);
                }
            }

            newTags.Add("has_pain");
            if (isDoer && !extraDoerTags.Contains("has_pain")) this.extraDoerTags.Add("has_pain");
            else if (!isDoer && !extraReceiverTags.Contains("has_pain")) this.extraReceiverTags.Add("has_pain");
        }
        if (expansion > 0) newTags.Add("has_expansion");

       // bool visibility = this.Package.job.isPlayerRelatedJob;

        if (pleasure > 0)
        {
            var newTags2 = new List<string>(newTags);
            newTags2.Add("pleasure");
            body.Owner.Skills.CheckExperienceGain(newTags2, isDoer ? ReceiverTargetTag : DoerTargetTag, (float)pleasure, isDoer, m.exp);
        }
        if (pain > 0)
        {
            var newTags2 = new List<string>(newTags);
            newTags2.Add("pain");
            body.Owner.Stats.AddOrModStatus("chara_status_pain_sex", (float)pain);
            body.Owner.Skills.CheckExperienceGain(newTags2, isDoer ? ReceiverTargetTag : DoerTargetTag, (float)pain, isDoer, m.exp);
        }
        if (expansion > 0)
        {
            var newTags2 = new List<string>(newTags);
            newTags2.Add("expansion");
            body.Owner.Skills.CheckExperienceGain(newTags2, isDoer ? ReceiverTargetTag : DoerTargetTag, expansion, isDoer, m.exp);
        }
        if (jobSex != null)
        {
            float summaryPleasureAfter = string.IsNullOrEmpty(body.Sensitivity) ? 0
                : body.Owner.Stats.GetStatusByStringMatch(body.Sensitivity)?.StoredSeverity ?? 0;
            var summaryPainStatus = body.Owner.Stats.GetStatusByStringMatch("chara_status_pain_sex");
            float summaryPainAfter = summaryPainStatus?.StoredSeverity ?? 0;
            // record gained pleasure and what pain took from it separately, not their net. The status change is the applied
            // net, so gained = change + deduction; a status that ignored the addition (eg. while climaxing) records nothing.
            double summaryPleasureChange = summaryPleasureAfter - summaryPleasureBefore;
            bool summaryPleasureApplied = summaryStimulation != null && (summaryPleasureChange != 0 || pleasure == 0);
            jobSex.RecordSummaryEffect(body.Owner.RefID, source?.RefID ?? -1,
                summaryPleasureApplied ? (float)Math.Max(0, summaryPleasureChange + summaryPainDeduction) : 0,
                summaryPleasureApplied ? (float)summaryPainDeduction : 0,
                Math.Max(0, Math.Abs(summaryPainAfter) - Math.Abs(summaryPainBefore)),
                summaryPainStatus?.SeverityIndex ?? 0);
        }
    }

    public void ModRelationshipResult(MessageCollect m,Character_Relationship rel, RelationshipScoreType type, int value)
    {
        if (rel.Owner.RefID == rel.TargetID &&
            (Package?.DuelProjection == true || EraDuelTouch.InvolvesGuest(DoerRef, ReceiverRef))) return;
        m.exp.AddRelations(rel.Owner.RefID, rel.TargetID, type, value);
        rel.ModRelationValue(type, value, true);
    }


    [JsonIgnore] public List<DelayedExpLogging> logExps = new List<DelayedExpLogging>();

    /// <summary>
    /// First experiences registered by the current Execute - read by command kojo fetched after Execute (result /
    /// climax kojo), where the dry run would already fail. Cleared on Execute start and by ActionPackage once
    /// ExecutePackage is done, so later ongoing kojo don't see it.
    /// </summary>
    [JsonIgnore] List<DelayedExpLogging> firstExpRegistered = new List<DelayedExpLogging>();
    public void ClearFirstExperienceRegistry() { firstExpRegistered.Clear(); }

    /// <summary>
    /// Command kojo self tags for a first experience happening in this interaction:
    /// firstexp_[class] for the actor losing it, firstexp_partner_[class] for the actor taking it.
    /// Before Execute: dry run on the parts chosen at acceptance (doerInternal / receiverInternal).
    /// After Execute: the first experiences it actually registered (incl. parts reached by penetration depth, e.g. womb).
    /// </summary>
    public List<string> GetFirstExperienceTags(Character_Trainable actor)
    {
        var tags = new List<string>();
        if (actor == null) return tags;
        if (firstExpRegistered.Count > 0)
        {
            foreach (var entry in firstExpRegistered)
            {
                var cls = entry.body.Base.sensitivityClassString;
                if (cls == "") continue;
                if (entry.body.Owner == actor) tags.Add("firstexp_" + cls);
                else if (entry.targetRef == actor.RefID) tags.Add("firstexp_partner_" + cls);
            }
        }
        else if (targetCOM != null && response >= Memory_Response.Accept)
        {
            CheckFirstExperience(actor, doerInternal, receiverInternal, tags);
            CheckFirstExperience(actor, receiverInternal, doerInternal, tags);
        }
        Utility.DistinctInPlace(tags);
        return tags;
    }

    void CheckFirstExperience(Character_Trainable actor, BodyInternal_Instance part, BodyInternal_Instance partnerPart, List<string> tags)
    {
        if (Package?.PreventFirstExperience == true) return;
        if (part == null || part.Owner == null || part.Base.sensitivityClassString == "") return;
        if (part.Owner != actor && (partnerPart == null || partnerPart.Owner != actor)) return;
        if (!part.WouldLoseFirstExperience(targetCOM.comTags, partnerPart == null ? null : partnerPart.Base.tags, BodyInternal_Instance.GetUnawareReason(part.Owner))) return;
        tags.Add((part.Owner == actor ? "firstexp_" : "firstexp_partner_") + part.Base.sensitivityClassString);
    }

    /// <summary>
    /// First experience loss kojo, one entry per body part: OnFirstExperience_[sensitivityClassString].
    /// expLog: exp log of the message collector the kojo is logged into - variant Results (modifyRelationship) register there.
    /// </summary>
    public static KojoCollector GetFirstExperienceKojo(DelayedExpLogging exp, EvaluationPackage ep, bool hasPermission, BodyInternal_Instance.UnawareReason unawareReason, ExperienceLog expLog)
    {
        var owner = exp.body.Owner;
        if (owner == null || !RelationshipManager.CanQueryKojo(owner)) return null;
        var cls = exp.body.Base.sensitivityClassString;
        if (cls == "") return null;
        var partner = scr_System_CampaignManager.current.FindInstanceByID(exp.targetRef);
        var rel = partner == null ? null : owner.Relationships.FindRelationshipWith(partner);

        string baseId = ep?.Package?.FirstExpKojoID;
        if (string.Equals(baseId, "none", StringComparison.OrdinalIgnoreCase)) return null;
        if (string.IsNullOrEmpty(baseId)) baseId = "OnFirstExperience";
        var kol = new KojoCollector(owner, baseId, "_" + cls);
        kol.LoadEP(ep, partner);
        // LoadEP shares the EP's own cached tag lists - copy so the tags below don't leak back into the EP
        kol = kol.Copy();

        kol.SelfTags.Add(hasPermission ? "firstexp_consent" : "firstexp_nonconsent");
        if (unawareReason != BodyInternal_Instance.UnawareReason.None) kol.SelfTags.Add("firstexp_unaware");
        else if (exp.body.HasUnawareExperience) kol.SelfTags.Add("firstexp_after_unaware");
        if (exp.targetBodytags != null) kol.TargetTags.AddRange(exp.targetBodytags);
        if (rel != null && rel.Relationship_Personal != null) kol.TargetTags.Add(rel.Relationship_Personal.ID);
        Utility.DistinctInPlace(kol.SelfTags);
        Utility.DistinctInPlace(kol.TargetTags);
        kol.expLog = expLog;

        if (partner == null && !string.IsNullOrEmpty(exp.targetName)) kol.targetNameOverride = exp.targetName;
        kol = owner.Relationships.GetKOJOMessage_Suffix(kol);
        if (kol != null) kol.SetVisibleToAll();
        return kol;
    }

    public class DelayedExpLogging
    {
        public BodyInternal_Instance body;
        public string targetName, comName, comID;
        public List<string> comtags, targetBodytags;
        public int targetRef;
        // loose (unlocalized) parts of targetName/comName, so first experience descs can be rebuilt under another localization
        public string targetActorName = "", targetPartID = "";
        public int comVariant = -1;
        public DelayedExpLogging(BodyInternal_Instance body, int targetRef, string targetName, string comID,  string comName, List<string> comtags, List<string> targetBodytags)
        {
            this.body = body;
            this.comID = comID;
            this.targetRef = targetRef;
            this.targetName = targetName;
            this.comName = comName;
            this.comtags = comtags;
            this.targetBodytags = targetBodytags;
        }
    }
}
