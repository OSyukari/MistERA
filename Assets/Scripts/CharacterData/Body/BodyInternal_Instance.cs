using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

public enum Ranking
{
    None,
    F,
    E,
    D,
    C,
    B,
    A,
    S
}

public class BodyInternal_Instance : I_TraceHolder
{
    public BodyInternal_Womb womb = null;
    /// <summary>RefID of the Item_Instance owning this artificial organ (-1 for biological organs). Omitted from saves when -1.</summary>
    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    [System.ComponentModel.DefaultValue(-1)]
    public int sourceItemRef = -1;
    [JsonIgnore] public bool IsArtificial => sourceItemRef >= 0 || (Base?.isArtificial ?? false);

    //---- traces (Docs/Body/Plan_BodyTraces.md) ----
    [JsonProperty] List<TraceInstance> traces = null;
    public bool ShouldSerializetraces() { return traces != null && traces.Count > 0; }
    [JsonIgnore] public List<TraceInstance> Traces { get { if (traces == null) traces = new List<TraceInstance>(); return traces; } }
    [JsonIgnore] public bool HasTraces { get { return traces != null && traces.Count > 0; } }
    static readonly List<BodyPartEquipSlot> noSlots = new List<BodyPartEquipSlot>();
    [JsonIgnore] public List<BodyPartEquipSlot> TraceSlots { get { return Base?.traceSlots ?? noSlots; } }
    [JsonIgnore] public bool AllowTraces { get { return TraceSlots.Count > 0; } }
    [JsonIgnore] public bool CanLeaveTraces { get { return Base != null && Base.canLeaveTraces; } }
    [JsonIgnore] public List<string> LeaveTraceIDs { get { return Base?.leaveTraceIDs; } }
    [JsonIgnore] public I_TraceHolder ParentHolder { get { return Parent; } }
    [JsonIgnore] public List<BodyPartEquipSlot> OwnSlots { get { return Base?.AvailableSlots ?? noSlots; } }
    [JsonIgnore] public List<BodyPartEquipSlot> UnderSlots { get { return Base?.coverSlots ?? noSlots; } }
    [JsonIgnore] public string TraceHolderID { get { return baseID; } }
    /// <summary> an organ's own slots sit under its parent's coverSlots: the organ's coverage decides </summary>
    public bool IsSlotVisible(BodyPartEquipSlot slot) { return GetRevealingScore(BodyEquipLayer.None) < 2; }

    /// <summary> this organ's traces (visibleOnly: while it is uncovered) </summary>
    public void GetTraces(List<(I_TraceHolder holder, TraceInstance trace)> result, bool visibleOnly = false)
    {
        if (!HasTraces) return;
        foreach (var t in traces)
        {
            if (!visibleOnly || IsSlotVisible(t.slot)) result.Add((this, t));
        }
    }

    [JsonProperty] protected long firstExperience = 0, lastExperience = 0;
    [JsonProperty] protected string firstExpDesc = "", lastExpDesc = "";

    [JsonIgnore] public string FirstExperienceDesc { get { return this.firstExpDesc; } }

    public enum UnawareReason { None, Sleeping, Timestop }

    // first experience taken while owner was unaware (sleeping/unconscious/timestopped). Kept apart from
    // firstExperience (aware) - an unaware loss doesn't block the aware one, but once the aware first experience
    // is filled the unaware one stays permanently empty.
    // unawareExperience is the memory tick of the loss event, same as firstExperience - the memory entry
    // (permanent, "important") carries every related actor.
    [JsonProperty] protected long unawareExperience = 0;

    // written once when the loss happens, never modified. unawareExpDesc is the snapshot in the localization of
    // that time; the loose fields rebuild it under the current localization. Target name is stored since the
    // target actor may no longer exist.
    [JsonProperty] protected string unawareExpDesc = "", unawareDescKey = "", unawareTargetName = "", unawareTargetPartID = "", unawareComID = "";
    [JsonProperty] protected int unawareComVariant = -1;

    [JsonIgnore] public bool HasUnawareExperience { get { return this.unawareExperience != 0; } }

    // Negative ticks cannot collide with a live memory or the rewritable generation marker (1).
    internal const long HistoricalFirst = -1;
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] internal InheritedHistory.Record inheritedFirst;
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] internal InheritedHistory.Record inheritedUnaware;

    internal void InheritFirst(bool unaware, string description, InheritedHistory.Record history)
    {
        if (unaware)
        {
            unawareExperience = HistoricalFirst;
            unawareExpDesc = description;
            unawareDescKey = unawareTargetName = unawareTargetPartID = unawareComID = "";
            unawareComVariant = -1;
            inheritedUnaware = history;
        }
        else
        {
            firstExperience = HistoricalFirst;
            firstExpDesc = description;
            inheritedFirst = history;
            cache_firstEXP = null;
        }
    }

    /// <summary> body regenerate (Docs/Body/Plan_BodyRegenerate.md): the old organ's first / last / unaware experience records move to the new one </summary>
    public void CopyRecordsFrom(BodyInternal_Instance old)
    {
        if (old == null) return;
        firstExperience = old.firstExperience;
        inheritedFirst = old.inheritedFirst;
        inheritedUnaware = old.inheritedUnaware;
        lastExperience = old.lastExperience;
        firstExpDesc = old.firstExpDesc;
        lastExpDesc = old.lastExpDesc;
        unawareExperience = old.unawareExperience;
        unawareExpDesc = old.unawareExpDesc;
        unawareDescKey = old.unawareDescKey;
        unawareTargetName = old.unawareTargetName;
        unawareTargetPartID = old.unawareTargetPartID;
        unawareComID = old.unawareComID;
        unawareComVariant = old.unawareComVariant;
    }

    /// <summary> body regenerate: every content item (cum, ingested items, foetus items) is taken out and unregistered. Returns the count </summary>
    public int DiscardContents()
    {
        int count = 0;
        var refs = new List<int>(ContainedRefs_Delays.Keys);
        foreach (var r in refs)
        {
            var item = scr_System_CampaignManager.current.FindItemInstanceByID(r);
            ExtractContent(r);
            if (item == null) continue;
            scr_System_CampaignManager.current.Unregister(item);
            count++;
        }
        return count;
    }

    /// <summary> this part can lose its virginity at all (has a first-experience text and virginityLossTags) </summary>
    [JsonIgnore] public bool CanLoseVirginity { get { return Base != null && Base.firstExperienceDesc != "" && Base.virginityLossTags.Count > 0; } }
    /// <summary> can lose it and has neither an aware nor an unaware first experience. Plain fields only (safe on a detached copy). </summary>
    [JsonIgnore] public bool IsVirgin { get { return CanLoseVirginity && this.firstExperience == 0 && this.unawareExperience == 0; } }

    /// <summary>
    /// Unaware loss desc rebuilt under current localization, falls back to the stored snapshot when the
    /// COM / target body part definition no longer exists.
    /// </summary>
    [JsonIgnore] public string UnawareExperienceDesc
    {
        get
        {
            if (inheritedUnaware != null && unawareExpDesc == "") return InheritedHistory.BeforeCampaign;
            var s = BuildUnawareDesc(unawareDescKey, unawareTargetName, unawareTargetPartID, unawareComID, unawareComVariant);
            return s ?? unawareExpDesc;
        }
    }

    string BuildUnawareDesc(string descKey, string targetName, string targetPartID, string comID, int comVariant)
    {
        if (descKey == "") return null;
        var com = comID == "" ? null : scr_System_Serializer.current.MasterList.COMs.GetByID(comID);
        if (com == null) return null;
        string target = targetName;
        if (targetPartID != "")
        {
            var partBase = scr_System_Serializer.current.GetByNameOrID_BodyInternal_Base(targetPartID);
            if (partBase == null) return null;
            target = LocalizeDictionary.QueryThenParse("bodyPart_Fulldisplayname").Replace("$name$", targetName).Replace("$part$", partBase.DisplayName);
        }
        return LocalizeDictionary.QueryThenParse(descKey).Replace("$target$", target).Replace("$command$", com.DisplayName(comVariant)).Replace("$partname$", this.DisplayName);
    }

    Memory_Entry cache_firstEXP = null, cache_lastEXP = null;
    /// <summary>Drop cached memory entries - called when entries get merged away (MemoryManager.MergeLLMSession).</summary>
    public void ClearExperienceCache() { cache_firstEXP = null; cache_lastEXP = null; }
    [JsonIgnore] public Memory_Entry FirstExperience { get
        {
            if (firstExperience <= 0) return null;
            if (Base.firstExperienceDesc == "") return null;
            if (cache_firstEXP == null)
            {
                cache_firstEXP = Owner.Memory.FindEntryByDateTimeTick(firstExperience);
            }
            return cache_firstEXP;
        } 
    }

    [JsonIgnore]
    public string Image
    {
        get
        {
            if (canContain && basePointer.images_volume.Count > 0)
            {
                var fillPercentage = this.ExpandedCapacityPercentageLiquid;
                var maxcount = basePointer.images_volume.Count;
                int index = (int)Math.Clamp(fillPercentage * maxcount, 0, maxcount - 1);

                if (index != 0) return basePointer.images_volume[index];
                //return image based on fill percentage
            }
            if (basePointer.images_expansion != null && basePointer.images_expansion.Count > 0)
            {
                var solidPercentage = this.ExpandedCapacityPercentage;
                var maxcountSolid = basePointer.images_expansion.Count;
                var sklevel = ExpansionSkill == null ? 0 : ExpansionSkill.GetSkillLevel;
                int index = (int)Math.Clamp(solidPercentage * maxcountSolid, 0, maxcountSolid - 1);
                sklevel = Math.Clamp(sklevel, 0, basePointer.images_expansion.Count - 1);

                return basePointer.images_expansion[Math.Max(index, sklevel)];
            }
            else if (basePointer.images_volume.Count > 0) return basePointer.images_volume[0];
            else return "";
        }
    }

    public void UnequipByLayer(BodyEquipLayer filter, Revealing revealingScoreFilter = Revealing.Erotic)
    {
        foreach (var layer in this.equipLayers)
        {
            if (filter == BodyEquipLayer.None || layer <= filter)
            {
                foreach (BodyPartEquipSlot slot in this.availableSlots)
                {
                    var equip = this.GetEquip(layer, slot);
                    var comp = equip == -1 ? null : Owner?.Body?.ResolveEquip(equip)?.Comp_Equippable;
                    // items worn on the organ that cover nothing (condom, piercings) are not undressed - like other
                    // non-covering clothing; a condom comes off through its own command
                    if (comp != null && comp.revealing >= revealingScoreFilter
                        && (comp.coverSlot.Count > 0 || comp.CoversNipple))
                    {
                        if (string.IsNullOrEmpty(comp.UnequipEventID)) UnequipItem(equip);
                        else Owner.UnequipItem(equip, (int)revealingScoreFilter);
                    }
                }
            }
            else continue;
        }
    }
    [JsonIgnore] public Memory_Entry LastExperience { get 
        {
            if (lastExperience == 0) return null;
            if (cache_lastEXP == null)
            {
                cache_lastEXP = Owner.Memory.FindEntryByDateTimeTick(lastExperience);
            }
            return cache_lastEXP;
        }
    }

    [JsonIgnore]
    public bool isPregnant
    {
        get
        {
            return womb != null && womb.isPregnant;
        }
    }

    /// <summary>
    /// Pregnant and the contents (foetus + anything else) visibly expand this organ (isVisiblyExpanded)
    /// </summary>
    [JsonIgnore]
    public bool isVisiblyPregnant
    {
        get
        {
            return isPregnant && isVisiblyExpanded;
        }
    }

    /// <summary>
    /// Owner's awareness at the moment of a sex experience, matching GetActorTag's timestop/sleeping/unconscious tags.
    /// </summary>
    public static UnawareReason GetUnawareReason(Character_Trainable c)
    {
        if (c == null) return UnawareReason.None;
        if (c.isTimeStopped) return UnawareReason.Timestop;
        if (c.isSleeping || c.Stats.isConsciousnessUnconscious) return UnawareReason.Sleeping;
        return UnawareReason.None;
    }

    /// <summary>
    /// reason != None: owner unaware of the act - registered as the unaware first experience instead
    /// (see unawareExperience). Returns true on either kind of first experience registration.
    /// </summary>
    public bool NotifySexExperience(bool hasPermission, EvaluationPackage.DelayedExpLogging exp, UnawareReason reason)
    {
        string targetName = exp.targetName, comName = exp.comName;
        List<string> comtags = exp.comtags, targetBodyTag = exp.targetBodytags;
        // Duel projections record their AP memory on the represented character.
        var last = Owner.SocialIdentity.Memory.Last;
        if (last == null)
        {
            Debug.LogError($"error NotifySexExperience {Owner.FirstName} Last memory null");
            return false;
        }

        this.lastExperience = last.FinalEndTime.Ticks;
        this.lastExpDesc = LocalizeDictionary.QueryThenParse("bodyPart_internal_lastExpFormat").Replace("$target$", targetName).Replace("$command$", comName);

        // aware first experience filled: both closed (unaware one stays permanently empty)
        if (this.firstExperience != 0 || this.Base.firstExperienceDesc == "" || this.Base.virginityLossTags.Count < 1)
        {
            return false;
        }
        // only the first unaware loss is recorded
        if (reason != UnawareReason.None && this.unawareExperience != 0) return false;

        if (targetBodyTag != null && Utility.ListContainsLoose(targetBodyTag, this.Base.virginityLossTags))
        {
            if (scr_System_CentralControl.current.LogPrefs.DLog_Training) Debug.Log($"{Owner.FirstName} match firstexperience {DisplayName} on targetBodytags {String.Join(" ", targetBodyTag)}");
            if (reason != UnawareReason.None) RegisterUnawareExperience(exp, reason);
            else
            {
                this.firstExperience = lastExperience;
                this.firstExpDesc = LocalizeDictionary.QueryThenParse(hasPermission? "bodyPart_internal_expVirginLoss_cons" : "bodyPart_internal_expVirginLoss").Replace("$target$", targetName).Replace("$command$", comName).Replace("$partname$", this.DisplayName);
            }
            return true;
        }
        else if (Utility.ListContainsLoose(comtags, this.Base.virginityLossTags))
        {
            if (scr_System_CentralControl.current.LogPrefs.DLog_Training) Debug.Log($"{Owner.FirstName} match firstexperience {DisplayName} on comtags {String.Join(" ", comtags)}");
            if (reason != UnawareReason.None) RegisterUnawareExperience(exp, reason);
            else
            {
                this.firstExperience = lastExperience;
                this.firstExpDesc = LocalizeDictionary.QueryThenParse(hasPermission ? "bodyPart_internal_expVirginLoss_cons" : "bodyPart_internal_expVirginLoss").Replace("$target$", targetName).Replace("$command$", comName).Replace("$partname$", this.DisplayName);
            }
            return true;
        }
        else
        {

            return false;
            //Debug.LogError("Checking virginity loss with tags [" + String.Join(",", ownerTags) + "][" + String.Join(",", comtags) + "] with baseTags [" + String.Join(",", this.Base.virginityLossTags) + "]");
        }
    }

    /// <summary>
    /// Dry run of NotifySexExperience's gate - whether this interaction would register a first experience
    /// (aware or unaware), without changing anything. Used to tag command kojo before the loss is registered.
    /// </summary>
    public bool WouldLoseFirstExperience(List<string> comtags, List<string> targetBodyTag, UnawareReason reason)
    {
        if (this.firstExperience != 0 || this.Base.firstExperienceDesc == "" || this.Base.virginityLossTags.Count < 1) return false;
        if (reason != UnawareReason.None && this.unawareExperience != 0) return false;
        if (targetBodyTag != null && Utility.ListContainsLoose(targetBodyTag, this.Base.virginityLossTags)) return true;
        return comtags != null && Utility.ListContainsLoose(comtags, this.Base.virginityLossTags);
    }

    void RegisterUnawareExperience(EvaluationPackage.DelayedExpLogging exp, UnawareReason reason)
    {
        this.unawareExperience = lastExperience;
        this.unawareDescKey = reason == UnawareReason.Timestop ? "bodyPart_internal_expVirginLoss_unaware_timestop" : "bodyPart_internal_expVirginLoss_unaware_sleep";
        this.unawareTargetName = exp.targetActorName;
        this.unawareTargetPartID = exp.targetPartID;
        this.unawareComID = exp.comID;
        this.unawareComVariant = exp.comVariant;
        this.unawareExpDesc = BuildUnawareDesc(unawareDescKey, unawareTargetName, unawareTargetPartID, unawareComID, unawareComVariant)
            ?? LocalizeDictionary.QueryThenParse(unawareDescKey).Replace("$target$", exp.targetName).Replace("$command$", exp.comName).Replace("$partname$", this.DisplayName);
    }

    // Called by ExperienceInitializer at generation time to mark this body part as already
    // deflowered, without a real partner or memory entry. Timestamp 1 is non-zero so virginity
    // checks pass, but is never a real DateTime tick value so FirstExperience returns null.
    public bool WriteSexExperience(bool hasPermission, string targetName, string comName, List<string> actiontags)
    {
        if (lastExperience == 0 || lastExperience == 1)
        {
            this.lastExperience = 1;
            this.lastExpDesc = LocalizeDictionary.QueryThenParse("bodyPart_internal_lastExpFormat").Replace("$target$", targetName).Replace("$command$", comName);
        }

        if (this.firstExperience != 0 || this.Base.firstExperienceDesc == "" || this.Base.virginityLossTags.Count < 1)
        {
            // do nothing
            return false;
        }
        else if (actiontags != null && Utility.ListContainsLoose(actiontags, this.Base.virginityLossTags))
        {
            if (scr_System_CentralControl.current.LogPrefs.DLog_Training) Debug.Log($"{Owner.FirstName} match firstexperience {DisplayName} on targetBodytags {String.Join(" ", actiontags)}");
            this.firstExperience = 1;
            this.firstExpDesc = LocalizeDictionary.QueryThenParse(hasPermission ? "bodyPart_internal_expVirginLoss_cons" : "bodyPart_internal_expVirginLoss").Replace("$target$", targetName).Replace("$command$", comName).Replace("$partname$", this.DisplayName);
            return true;
        }
        else return false;
    }
    [JsonIgnore] public bool CanWriteGeneratedLast { get { return lastExperience == 0 || lastExperience == 1; } }

    // Called by ExperienceInitializer at generation time to mark this body part as already
    // deflowered, without a real partner or memory entry. Timestamp 1 is non-zero so virginity
    // checks pass, but is never a real DateTime tick value so FirstExperience returns null.
    public bool WriteSexExperience(bool hasPermission, ExperienceActor target, string comName, List<string> actiontags)
    {
        string targetDisplay = target.isLiteralName ? target.displayName : LocalizeDictionary.QueryThenParse(target.displayName);
        string insertionDisplay = string.IsNullOrEmpty(target.insertionName) ? "" : LocalizeDictionary.QueryThenParse(target.insertionName);

        if (lastExperience == 0 || lastExperience == 1)
        {
            this.lastExperience = 1;
            this.lastExpDesc = LocalizeDictionary.QueryThenParse("bodyPart_internal_lastExpFormat").Replace("$target$", targetDisplay).Replace("$command$", comName).Replace("$insertion$", insertionDisplay);
        }

        if (this.firstExperience != 0 || this.Base.firstExperienceDesc == "" || this.Base.virginityLossTags.Count < 1)
        {
            // do nothing
            return false;
        }
        else if (actiontags != null && Utility.ListContainsLoose(actiontags, this.Base.virginityLossTags))
        {
            if (scr_System_CentralControl.current.LogPrefs.DLog_Training) Debug.Log($"{Owner.FirstName} match firstexperience {DisplayName} on targetBodytags {String.Join(" ", actiontags)}");
            this.firstExperience = 1;
            this.firstExpDesc = LocalizeDictionary.QueryThenParse(hasPermission ? "bodyPart_internal_expVirginLoss_cons" : "bodyPart_internal_expVirginLoss").Replace("$target$", targetDisplay).Replace("$insertion$", insertionDisplay).Replace("$command$", comName).Replace("$partname$", this.DisplayName);
            return true;
        }
        else return false;
    }

    /// <summary>
    /// Rewrites generated first/last experience text with a real partner's name when an experience plug binds later,
    /// only for slots still carrying the generation marker (timestamp == 1).
    /// </summary>
    public void RewriteGeneratedExperience(bool consensual, string literalPartnerName, string actionNameKey, string insertionKey, bool rewriteFirst, bool rewriteLast)
    {
        string comName = string.IsNullOrEmpty(actionNameKey) ? "" : LocalizeDictionary.QueryThenParse(actionNameKey);
        string insertion = string.IsNullOrEmpty(insertionKey) ? "" : LocalizeDictionary.QueryThenParse(insertionKey);
        if (rewriteLast && lastExperience == 1)
        {
            this.lastExpDesc = LocalizeDictionary.QueryThenParse("bodyPart_internal_lastExpFormat").Replace("$target$", literalPartnerName).Replace("$command$", comName).Replace("$insertion$", insertion);
        }
        if (rewriteFirst && firstExperience == 1)
        {
            this.firstExpDesc = LocalizeDictionary.QueryThenParse(consensual ? "bodyPart_internal_expVirginLoss_cons" : "bodyPart_internal_expVirginLoss").Replace("$target$", literalPartnerName).Replace("$insertion$", insertion).Replace("$command$", comName).Replace("$partname$", this.DisplayName);
        }
    }
    public void Draw_FirstExperience(scr_HoverableText box)
    {
        box.SetExternalTooltip("");
        if (Base.firstExperienceDesc == "") { box.SetText(""); return; }
        string conscious = firstExpDesc != "" ? firstExpDesc : inheritedFirst != null
            ? InheritedHistory.BeforeCampaign : LocalizeDictionary.QueryThenParse(Base.firstExperienceDesc);
        if (unawareExperience == 0) box.SetText(conscious);
        else if (firstExperience != 0) box.SetText($"{UnawareExperienceDesc}\n{conscious}");
        // unaware loss only: owner still believes they're a virgin
        else box.SetText(UnawareExperienceDesc + LocalizeDictionary.QueryThenParse("bodyPart_internal_unaware_marker"));

        var mem = FirstExperience;
        if (mem == null && unawareExperience > 0) mem = Owner.Memory.FindEntryByDateTimeTick(unawareExperience);
        string tooltip = mem?.ToString(false, true, true) ?? "";
        if (inheritedUnaware != null) tooltip = inheritedUnaware.AppendTooltip(tooltip, unawareExpDesc);
        if (inheritedFirst != null) tooltip = inheritedFirst.AppendTooltip(tooltip, firstExpDesc);
        box.SetExternalTooltip(tooltip);
    }
    public void Draw_LastExperience(scr_HoverableText box)
    {
        if (lastExpDesc == "") box.SetText("");
        else box.SetText(lastExpDesc);
            
        if (LastExperience != null) box.SetExternalTooltip(LastExperience.ToString(false, true, true));
    }

    int expansionLevel = 0;
    int expansion = 0;
    int cumStimulation = 1;

    public void UpdateTimeHour()
    {
        // update from owner main
        //if (this.womb != null) womb.HourTick();
        if (this.canContain && Base != null) FlowCumHourly();
    }

    //---- cum flow (Docs/Body/Plan_InternalFluidFlow.md) ----
    // Only cum flows (sperm moves on its own). In = the deeper organ, Out = toward the outside; the hourly flow never
    // leaves the body - only a load pushed past max capacity spills out (PushCumOverflowOut).

    const float MinFlowAmount = 0.01f;
    // FlowCumHourly -> MoveCumTo never recurses, one buffer is enough
    static readonly List<Item_Instance_Cum> flowBuffer = new List<Item_Instance_Cum>();

    /// <summary> cum held here, ml </summary>
    [JsonIgnore] public float FlowableCum
    {
        get
        {
            float sum = 0;
            var contents = Contains;
            for (int i = 0; i < contents.Count; i++)
            {
                if (contents[i] is Item_Instance_Cum cum && cum.CumAmount > 0) sum += cum.CumAmount;
            }
            return sum;
        }
    }

    /// <summary> the organ a direction tag leads to; null for none, the outside ("ext") or an organ that holds nothing (clit) </summary>
    BodyInternal_Instance FlowTarget(string tag)
    {
        if (string.IsNullOrEmpty(tag) || tag == "ext" || Owner?.Body == null) return null;
        var target = Owner.Body.GetRandomInternalWithTag(tag);
        return target != null && target != this && target.canContain ? target : null;
    }

    /// <summary> the direction leads out of the body: "ext", or an organ that holds nothing (vagina -> clit) </summary>
    bool LeadsOutside(string tag)
    {
        return !string.IsNullOrEmpty(tag) && FlowTarget(tag) == null;
    }

    /// <summary> overflow out -> flow back -> seep in, each by its BodyInternal_Base share (0 = off) </summary>
    void FlowCumHourly()
    {
        float self = FlowableCum;
        if (self < MinFlowAmount) return;
        var def = Base;
        var outOrgan = def.overflowShare > 0 || def.backflowShare > 0 ? FlowTarget(def.tag_directionOut) : null;
        if (outOrgan != null && outOrgan.IsLiquidSealed) outOrgan = null;

        if (outOrgan != null && def.overflowShare > 0)
        {
            float excess = self - VolumeCapacity;
            if (excess > 0) self -= MoveCumTo(outOrgan, excess * def.overflowShare);
        }
        if (outOrgan != null && def.backflowShare > 0)
        {
            float outer = outOrgan.FlowableCum;
            if (self > outer) self -= MoveCumTo(outOrgan, (self - outer) * def.backflowShare);
        }
        if (def.seepTargetRatio > 0 && def.seepMaxStep > 0)
        {
            var inOrgan = FlowTarget(def.tag_directionIn);
            if (inOrgan != null && !inOrgan.IsLiquidSealed)
            {
                float missing = self * def.seepTargetRatio - inOrgan.FlowableCum;
                if (missing > 0) MoveCumTo(inOrgan, Math.Min(missing, self * def.seepMaxStep));
            }
        }
    }

    /// <summary> moves amount ml of cum (each father's share alike) into target quietly. Returns the ml moved </summary>
    float MoveCumTo(BodyInternal_Instance target, float amount)
    {
        if (target == null || amount < MinFlowAmount) return 0;
        flowBuffer.Clear();
        float moved = TakeCum(amount, flowBuffer);
        for (int i = 0; i < flowBuffer.Count; i++) target.ReceiveFlow(flowBuffer[i]);
        flowBuffer.Clear();
        if (moved > 0) Owner?.Body?.NotifyInternalsContentChange();
        return moved;
    }

    /// <summary>
    /// Takes amount ml of cum out of this organ, the same share of every father's cum (like Deflate) so the womb's
    /// weighted father pick stays fair. A fully taken item leaves as itself, a partly taken one is split into a new
    /// registered item. Returns the ml taken.
    /// </summary>
    float TakeCum(float amount, List<Item_Instance_Cum> result)
    {
        float total = FlowableCum;
        if (amount <= 0 || total <= 0) return 0;
        float ratio = Math.Min(1f, amount / total);
        float taken = 0;
        var contents = Contains;
        for (int i = contents.Count - 1; i >= 0; i--)
        {
            if (!(contents[i] is Item_Instance_Cum cum) || cum.CumAmount <= 0) continue;
            float part = cum.CumAmount * ratio;
            if (part <= 0) continue;
            if (cum.CumAmount - part <= 0.001f)
            {
                taken += cum.CumAmount;
                ExtractContent(cum.RefID);
                result.Add(cum);
            }
            else
            {
                cum.CumAmount -= part;
                result.Add(SplitCum(cum, part));
                taken += part;
            }
        }
        return taken;
    }

    /// <summary> a registered copy of source holding amount ml, same father; already counted (no second exp / stimulation) </summary>
    static Item_Instance_Cum SplitCum(Item_Instance_Cum source, float amount)
    {
        var split = WorldManager.Instantiate(source.raceID, source.baseID, source.templateID, source.nameOverwrite);
        split.ownerRefID = source.ownerRefID;
        split.CumAmount = amount;
        split.experienceTicked = true;
        return split;
    }

    /// <summary> flowed-in cum: merges into the same father's cum here, else sits with its own digest delay. No exp, message or memory </summary>
    void ReceiveFlow(Item_Instance_Cum cum)
    {
        var contents = Contains;
        for (int i = 0; i < contents.Count; i++)
        {
            if (contents[i] is Item_Instance_Cum existing && existing != cum && existing.Merge(cum))
            {
                scr_System_CampaignManager.current.Unregister(cum);
                return;
            }
        }
        var method = cum.Comp_Ingestible?.GetIngestMethod(this.Base.tags);
        ContainedRefs_Delays[cum.RefID] = method == null ? 0 : (int)Utility.RandVariation(method.digestDelay, method.digestDelayVariation);
        contains_cache = null;
    }

    /// <summary>
    /// item left the body from this organ: leakTraceRatio of it lands as its leak trace (vagina / anus -> lower body,
    /// mouth -> face, may spread), the rest goes on the floor
    /// </summary>
    void SpillToOutside(Item_Instance item)
    {
        var ing = item?.Comp_Ingestible;
        if (ing == null) return;
        float amount = ing.amount;
        float traceAmount = amount * Math.Clamp(Base.leakTraceRatio, 0f, 1f);
        if (traceAmount > 0 && ing.LeakTraceID != "")
        {
            var source = item is Item_Instance_Cum cum ? TraceSource.FromCum(cum) : new TraceSource();
            if (TraceUtility.Land(this, null, ing.LeakTraceID, traceAmount, source) == null) traceAmount = 0;
        }

        var room = Owner == null ? null : scr_System_CampaignManager.current.Map.FindRoomByChara(Owner.RefID);
        ing.amount = amount - traceAmount;
        if (ing.amount > 0.001f && room != null) room.AddItem(item);
        else scr_System_CampaignManager.current.Unregister(item);
    }

    public void UpdateTimeMinute(TimeSpan t)
    {
        if (!this.canContain) return;

        // TotalMinutes, not Minutes: the Minutes component is 0 for whole-hour spans (EndDormantState catch-up)
        int totalMinutes = (int)t.TotalMinutes;
        List<Item_Instance> delete = new List<Item_Instance>();
        foreach (var content in Contains)
        {
            var comp = content.Comp_Ingestible;
            var methods = comp == null ? new List<ItemComponentTemplate_Ingestible.Ingestible_IngestMethod>() : comp.ingestMethod.FindAll(x => this.hasTag(x.bodyTags));

            if (methods.Count > 0)
            {
                float amount = methods[0].digestSpeed;
                int digestMinutes = totalMinutes;
                if (ContainedRefs_Delays.TryGetValue(content.RefID, out var value) && value > 0)
                {
                    int timeTick = Math.Min(totalMinutes, value);
                    ContainedRefs_Delays[content.RefID] -= timeTick;
                    // only the part of t left after the delay ran out is spent digesting
                    digestMinutes = totalMinutes - timeTick;
                }

                // never digest past what's left, so a long span can't over-apply digestion statuses
                if (amount < 0 && comp.amount > 0) digestMinutes = Math.Min(digestMinutes, (int)Math.Ceiling(comp.amount / -amount));

                if (digestMinutes > 0)
                {
                    comp.amount += amount * digestMinutes;

                    foreach (var method in methods)
                    {
                        Digest(method, digestMinutes, amount);
                    }
                }

                if (comp.amount <= 0 && (!ContainedRefs_Delays.TryGetValue(content.RefID, out var remaining) || remaining <= 0)) delete.Add(content);
            }

        }
        foreach (Item_Instance item in delete)
        {
            ContainedRefs_Delays.Remove(item.RefID);
            scr_System_CampaignManager.current.Unregister(item);
        }
        if (delete.Count > 0) contains_cache = null;



        delete.Clear();

        // Digest liquid held inside equipped cavity containers (e.g. inserted beer can / wine bottle) without
        // moving the liquid into Contains (avoids double-counting bottle + liquid volume) and without deleting the bottle.
        if (contentsIndex != null && Owner?.Body != null && totalMinutes > 0)
        {
            foreach (var pair in contentsIndex)
            {
                if (pair.Value == -1) continue;
                var equip = Owner.Body.ResolveEquip(pair.Value);
                var comp = equip?.Comp_Ingestible;
                if (comp == null || comp.amount <= 0f) continue;
                var methods = comp.ingestMethod.FindAll(x => this.hasTag(x.bodyTags));
                if (methods.Count < 1) continue;

                float amount = methods[0].digestSpeed;
                int digestMinutes = totalMinutes;
                if (ContainedRefs_Delays.TryGetValue(equip.RefID, out var delayVal) && delayVal > 0)
                {
                    int timeTick = Math.Min(totalMinutes, delayVal);
                    ContainedRefs_Delays[equip.RefID] -= timeTick;
                    digestMinutes = totalMinutes - timeTick;
                }
                if (amount < 0 && comp.amount > 0) digestMinutes = Math.Min(digestMinutes, (int)Math.Ceiling(comp.amount / -amount));
                if (digestMinutes > 0)
                {
                    comp.amount = Math.Max(0f, comp.amount + amount * digestMinutes);
                    foreach (var method in methods)
                        Digest(method, digestMinutes, amount);
                }
            }
        }
    }

    /// <summary>
    /// On unequipping an inserted liquid container (beer can / wine bottle), transfers any undigested liquid into this
    /// organ so it remains inside to digest or expel now that the seal is removed.
    /// </summary>
    public void TransferRemainingLiquidFromEquip(Item_Instance equipItem)
    {
        var comp = equipItem?.Comp_Ingestible;
        if (!canContain || comp == null || comp.amount <= 0.001f) return;
        float remaining = comp.amount;
        comp.amount = 0f;
        ContainedRefs_Delays.Remove(equipItem.RefID);
        var liquid = SplitIngestible(equipItem, remaining);
        if (liquid != null) Ingest(liquid);
    }

    private void Digest(ItemComponentTemplate_Ingestible.Ingestible_IngestMethod method, int minutes, float amount)
    {
        if (method.giveStatus != null && method.giveStatus.Length > 0) this.owner.Stats.AddOrModStatus(method.giveStatus, -amount * method.amountMod * minutes);
    }

    public string baseID = "";

    private BodyInternal_Base basePointer = null;
    [JsonIgnore] public BodyInternal_Base Base
    {
        get
        {
            if (basePointer == null && baseID != "") basePointer = scr_System_Serializer.current.GetByNameOrID_BodyInternal_Base(baseID);
            return basePointer;
        }
    }

    [JsonProperty] List<Tuple<int, string>> lastInteactedRefs = new List<Tuple<int, string>>();
    private List<BodyInternal_Instance> lastinteractedRefs_cache = null;
    [JsonIgnore] public List<BodyInternal_Instance> LastInteactedRefs
    { get {
            if (lastInteactedRefs == null) lastInteactedRefs = new List<Tuple<int, string>>();
            if (lastinteractedRefs_cache == null)
            {
                lastinteractedRefs_cache = new List<BodyInternal_Instance>();

                foreach(var i in lastInteactedRefs)
                {
                    if (i.Item1 == -1 && i.Item2 != null && i.Item2.StartsWith("item:") && int.TryParse(i.Item2.Substring(5), out int itemRef))
                    {
                        var art = scr_System_CampaignManager.current.FindItemInstanceByID(itemRef)?.Comp_BodyInternal?.GetOrCreateInternal(itemRef);
                        if (art != null) lastinteractedRefs_cache.Add(art);
                        continue;
                    }
                    var found = scr_System_CampaignManager.current.FindInstanceByID(i.Item1)?.Body?.GetRandomInternalWithBaseID(i.Item2);
                    if (found != null) lastinteractedRefs_cache.Add(found);
                }
            }
            return lastinteractedRefs_cache;
        } }
    public void LogLastInteractedRef(BodyInternal_Instance instance)
    {
        if (instance == null) return;
        if (lastInteactedRefs == null) lastInteactedRefs = new List<Tuple<int, string>>();

        if (instance.IsArtificial && instance.sourceItemRef >= 0)
        {
            string key = "item:" + instance.sourceItemRef;
            if (lastInteactedRefs.Find(x => x.Item1 == -1 && x.Item2 == key) == null)
                lastInteactedRefs.Add(new Tuple<int, string>(-1, key));
            lastinteractedRefs_cache = null;
            return;
        }
        if (instance.Owner == null) return;

        if (lastInteactedRefs.Find(x=>x.Item1 == instance.Owner.RefID && x.Item2 == instance.baseID) == null) lastInteactedRefs.Add(new Tuple<int, string>(instance.Owner.RefID, instance.baseID));
        lastinteractedRefs_cache = null;
        //if (scr_System_CentralControl.current.DLOG_NSFW.log_Cum) Debug.Log($"[LogLastInteractedRef] {Owner?.FirstName}.{baseID} <- {instance.Owner.FirstName}.{instance.baseID}");
    }
    public void ClearLastInteractedRefs()
    {
        if (scr_System_CentralControl.current.DLOG_NSFW.log_Cum && lastInteactedRefs != null && lastInteactedRefs.Count > 0)
        {
            List<string> ss = new List<string>();
            foreach(var i in lastInteactedRefs)
            {
                ss.Add($"{i.Item1} {i.Item2}");
            }

            Debug.Log($"[LogLastInteractedRef] {Owner?.FirstName}.{baseID} cleared, previously contains {ss.Count}\n{String.Join("\n", ss)}");
        }
        if (lastInteactedRefs == null) lastInteactedRefs = new List<Tuple<int, string>>();
        lastInteactedRefs.Clear();
        lastinteractedRefs_cache = null;
    }

    [JsonIgnore] public BodyPart_Instance Parent = null;

    public BodyInternal_Instance()
    {

    }

    public void ReEstablishParent(BodyPart_Instance c)
    {
        this.owner = c.Owner;
        this.ownerRefID = c.Owner.RefID;

        this.Parent = c;
        // Test saves from before nipple pasties shared the piercing slot.
        if (contentsIndex != null && contentsIndex.TryGetValue("Skin||NippleCover", out int oldPasty))
        {
            contentsIndex.Remove("Skin||NippleCover");
            if (oldPasty != -1 && GetSkinEquipment("Skin||Nipples") == -1)
                contentsIndex["Skin||Nipples"] = oldPasty;
        }
        if (HasTraces) TraceUtility.FixSlots(this);
        // save migration: a replaced command ID would drop the unaware-experience text
        COM_LegacyIDs.Migrate(ref unawareComID);

        if (this.womb != null)
        {
            womb.ReEstablishParent(this);
            Owner.RegisterWomb(this.womb);
        }
    }
    public bool Initialize(Character_Trainable cc, string baseID, BodyPart_Instance c)
    {
        ReEstablishParent(c);

        this.baseID = $"{cc.BaseID}_{baseID}";
        basePointer = scr_System_Serializer.current.GetByNameOrID_BodyInternal_Base(this.baseID);
        if (basePointer == null)
        {
            this.baseID = baseID;
            basePointer = scr_System_Serializer.current.GetByNameOrID_BodyInternal_Base(this.baseID);
        }

        if (Base == null) return false;

        if (Base.depthRatio != 0)
        {
            orifice_depth = (float)Owner.Body.Height * Base.depthRatio;
        }
        else if (Base.fixedDepth > 0f) orifice_depth = Base.fixedDepth;

        if (Base.sizeRatio != 0)
        {
            orifice_size = Mathf.Sqrt((float)(Owner.Body.Height * Owner.Body.Weight)) * Base.sizeRatio;// Base.sizeRatio == 0 ? 0 : Utility.RandVariation(Owner.Body.Height, 0.1f) * Base.sizeRatio;
        }
        else if (Base.fixedSize > 0f) orifice_size = Base.fixedSize;

        if (Base.volumeRatio != 0)
        {
            volume_capacity = (float)Owner.Body.Height/100f * (float)Owner.Body.Weight * Base.volumeRatio;
            //Debug.Log($"Generating intenral volume, height {Owner.Body.Height} ratio {Base.volumeHeightRatio} mass {Base.volumeMassRatio} BMI {Owner.Body.BMI}, result {volume_capacity}");
        }

        contentsIndex.Clear();

        foreach (BodyEquipLayer i in equipLayers)
        {
            foreach (BodyPartEquipSlot j in availableSlots)
            {
                contentsIndex.Add(i.ToString()+"||"+j.ToString(), -1);
            }
        }

        return true;
    }

    /// <summary>Initializes an item-backed artificial organ without requiring a biological owner yet.</summary>
    public bool InitializeArtificial(string internalBaseID, int itemRefID, float sizeOverride = 0f, float depthOverride = 0f, float volumeOverride = 0f)
    {
        this.baseID = internalBaseID ?? "";
        this.sourceItemRef = itemRefID;
        basePointer = scr_System_Serializer.current?.GetByNameOrID_BodyInternal_Base(this.baseID);
        if (Base == null) return false;

        orifice_depth = depthOverride > 0f ? depthOverride : Base.fixedDepth;
        orifice_size = sizeOverride > 0f ? sizeOverride : Base.fixedSize;
        volume_capacity = volumeOverride > 0f ? volumeOverride : Base.fixedVolume;

        contentsIndex.Clear();
        foreach (BodyEquipLayer i in equipLayers)
            foreach (BodyPartEquipSlot j in availableSlots)
                contentsIndex.Add(i.ToString() + "||" + j.ToString(), -1);
        return true;
    }

    /// <summary>Attaches this item-backed artificial organ to a host body part while the item is worn.</summary>
    public void AttachToPart(BodyPart_Instance hostPart, int itemRefID)
    {
        sourceItemRef = itemRefID;
        Parent = hostPart;
        owner = hostPart?.Owner;
        ownerRefID = owner != null ? owner.RefID : -1;
        _displayNameFull = string.Empty;
        if (HasTraces) TraceUtility.FixSlots(this);
    }

    /// <summary>Binds an unequipped handheld toy's artificial organ to an acting owner for a COM_SexToy round.</summary>
    public void AttachToOwner(Character_Trainable actor, int itemRefID)
    {
        sourceItemRef = itemRefID;
        Parent = null;
        owner = actor;
        ownerRefID = actor != null ? actor.RefID : -1;
        _displayNameFull = string.Empty;
    }

    /// <summary>Detaches this item-backed artificial organ when the item is unequipped or lost.</summary>
    public void DetachFromPart()
    {
        Parent = null;
        owner = null;
        ownerRefID = -1;
        _displayNameFull = string.Empty;
    }

    [JsonIgnore] public Ranking Rank_Depth
    {
        get
        {
            //int counter = 0;
            Ranking previous = Ranking.None;
            // 3 6 9 12 15 18 21
            if (hasTag("vagina"))
            {
                foreach (float f in UtilityEX.Ranking_V_depth)
                {
                    if (orifice_depth >= f) previous = (Ranking)Array.IndexOf(UtilityEX.Ranking_V_depth, f);
                    else return previous;
                }
                return previous;
            }
            else if (hasTag("penis"))
            {
                foreach (float f in UtilityEX.Ranking_P_depth)
                {
                    if (orifice_depth >= f) previous = (Ranking)Array.IndexOf(UtilityEX.Ranking_P_depth, f);
                    else return previous;
                }
                return previous;
            }
            else if (hasTag("anus"))
            {
                foreach (float f in UtilityEX.Ranking_A_depth)
                {
                    if (orifice_depth >= f) previous = (Ranking)Array.IndexOf(UtilityEX.Ranking_A_depth, f);
                    else return previous;
                }
                return previous;
            }
            else if (hasTag("mouth"))
            {
                foreach (float f in UtilityEX.Ranking_M_depth)
                {
                    if (orifice_depth >= f) previous = (Ranking)Array.IndexOf(UtilityEX.Ranking_M_depth, f);
                    else return previous;
                }
                return previous;
            }
            else
            {
                return Ranking.None;
            }
        }
    }

    [JsonIgnore] public Ranking Rank_Size
    {
        get
        {
            //int counter = 0;
            Ranking previous = Ranking.None;
            // 3 6 9 12 15 18 21
            if (hasTag("vagina"))
            {
                foreach (float f in UtilityEX.Ranking_V_size)
                {
                    if (orifice_size >= f) previous = (Ranking)Array.IndexOf(UtilityEX.Ranking_V_size, f);
                    else return previous;
                }
                return previous;
            }
            else if (hasTag("penis"))
            {
                foreach (float f in UtilityEX.Ranking_P_size)
                {
                    if (orifice_size >= f) previous = (Ranking)Array.IndexOf(UtilityEX.Ranking_P_size, f);
                    else return previous;
                }
                return previous;
            }
            else if (hasTag("anus"))
            {
                foreach (float f in UtilityEX.Ranking_A_size)
                {
                    if (orifice_size >= f) previous = (Ranking)Array.IndexOf(UtilityEX.Ranking_A_size, f);
                    else return previous;
                }
                return previous;
            }
            else if (hasTag("mouth"))
            {
                foreach (float f in UtilityEX.Ranking_M_size)
                {
                    if (orifice_size >= f) previous = (Ranking)Array.IndexOf(UtilityEX.Ranking_M_size, f);
                    else return previous;
                }
                return previous;
            }
            else
            {
                return Ranking.None;
            }
        }
    }



    [JsonIgnore] public bool needLubrication { get { return Base.needLubrication; } }

    /// <summary>Owner-derived lubrication points; missing or ineligible definitions contribute zero.</summary>
    [JsonIgnore] public float DerivedLubrication
    {
        get
        {
            var definition = Base;
            if (definition == null || string.IsNullOrWhiteSpace(definition.lubricationStatID)) return 0;
            var stat = Owner?.Stats?.GetDerivedStat(definition.lubricationStatID);
            if (stat == null) return 0;
            float value = stat.FinalValue();
            return float.IsNaN(value) || float.IsInfinity(value) ? 0 : Math.Max(0, value);
        }
    }

    /// <summary>Total ml of liquid traces currently coating this organ's surface (saliva, lube, love juice, cum). Zero allocation.</summary>
    [JsonIgnore] public float SurfaceLiquidAmount
    {
        get
        {
            if (traces == null || traces.Count == 0) return 0f;
            float sum = 0f;
            for (int i = 0; i < traces.Count; i++)
            {
                var t = traces[i];
                if (t == null || t.amount <= 0f) continue;
                if (TraceUtility.GetDefinition(t.traceID) is TraceDefinition_Temporary tmp && tmp.matter == TraceMatter.Liquid)
                    sum += t.amount;
            }
            return sum;
        }
    }

    /// <summary>Lubrication points from all liquid currently in this organ, measured in ml.</summary>
    [JsonIgnore] public float ContainedLiquidLubricationBonus => GetContainedLiquidLubricationBonus(0f);

    float GetContainedLiquidLubricationBonus(float extraLiquidMl)
    {
        var definition = Base;
        if (definition == null) return 0;
        float maximum = definition.liquidLubricationBonusMax;
        float halfAmount = definition.liquidLubricationHalfAmountMl;
        if (maximum <= 0 || float.IsNaN(maximum) || float.IsInfinity(maximum)
            || halfAmount <= 0 || float.IsNaN(halfAmount) || float.IsInfinity(halfAmount)) return 0;
        float amount = CurrentlyContainedLiquid + Math.Max(0f, extraLiquidMl);
        if (amount <= 0 || float.IsNaN(amount) || float.IsInfinity(amount)) return 0;
        float bonus = (float)(maximum / (1.0 + (double)halfAmount / amount));
        return float.IsNaN(bonus) || float.IsInfinity(bonus) ? 0 : Math.Max(0, bonus);
    }

    /// <summary>Body-local lubrication points, evaluated live without storing liquid or queuing changes.</summary>
    [JsonIgnore] public float EffectiveLubrication
    {
        get
        {
            return (float)Math.Min(float.MaxValue, (double)DerivedLubrication + ContainedLiquidLubricationBonus);
        }
    }

    /// <summary>
    /// Signed sex-DC modifier while this organ is penetrated, from EffectiveLubrication (plus any surface liquid
    /// carried on the penetrator) and its definition's lubricationDC curve. False when the organ needs no lubrication.
    /// </summary>
    public bool TryGetLubricationDCModifier(out int value, float extraLiquidMl = 0f)
    {
        value = 0;
        if (!needLubrication) return false;
        var def = Base;
        if (def.lubricationDCMin > def.lubricationDCMax || (def.lubricationDCScale == 0 && def.lubricationDCOffset == 0)
            || float.IsNaN(def.lubricationDCScale) || float.IsInfinity(def.lubricationDCScale)
            || float.IsNaN(def.lubricationDCOffset) || float.IsInfinity(def.lubricationDCOffset)) return false;
        float lubrication = extraLiquidMl > 0f
            ? (float)Math.Min(float.MaxValue, (double)DerivedLubrication + GetContainedLiquidLubricationBonus(extraLiquidMl))
            : EffectiveLubrication;
        if (float.IsNaN(lubrication) || float.IsInfinity(lubrication)) return false;
        value = (int)Math.Truncate(Math.Clamp((double)lubrication * def.lubricationDCScale + def.lubricationDCOffset, def.lubricationDCMin, def.lubricationDCMax));
        return true;
    }

    /// <summary> Lubricated enough that penetration takes no lubrication penalty (or needs no lubrication). </summary>
    [JsonIgnore] public bool IsSufficientlyLubricated { get { return !TryGetLubricationDCModifier(out int value) || value >= 0; } }


    protected SkillInstance _sensitivitySkill = null;
    [JsonIgnore] public SkillInstance SensitivitySkill
    {
        get
        {
            if (_sensitivitySkill == null && this.Base.sensitivityClassString != "")
            {
                _sensitivitySkill = Owner.GetSkill("skill_sensitivity_" + this.Base.sensitivityClassString);
            }
            return _sensitivitySkill;
        }
    }

    protected SkillInstance _expansionSkill = null;
    [JsonIgnore]
    public SkillInstance ExpansionSkill
    {
        get
        {
            if (_expansionSkill == null && this.canBePenetrated && this.Base.sensitivityClassString != "")
            {
                _expansionSkill = Owner.GetSkill("skill_expansion_" + this.Base.sensitivityClassString);
            }
            return _expansionSkill;
        }
    }

    protected Status_Instance GetOwnerStimulationStatus(string s)
    {
        switch (Base.sensitivityClassString)
        {
            case "C": return Owner.Stats.Sex_C;
            case "V": return Owner.Stats.Sex_V;
            case "A": return Owner.Stats.Sex_A;
            case "B": return Owner.Stats.Sex_B;
            case "W": return Owner.Stats.Sex_W;
            case "M": return Owner.Stats.Sex_M;
            default: return null;
        }
    }

    bool _cached_status = false;
    Status_Instance _status_cache = null;

    public void TryModOwnerStimulationStatus(float value)
    {
        if (!_cached_status)
        {
            _cached_status = true;
            _status_cache = GetOwnerStimulationStatus(this.Base.sensitivityClassString);
        }
        if (_status_cache == null) return;
        Owner.Stats.AddOrModStatus(_status_cache.ID, value);
    }

    [JsonIgnore]public int MaxSensitivity
    {
        get
        {
            if (Base.maxSensitivityStatString == "") return 0;
            //Debug.Log("Fetching " + Base.maxSensitivityStatString+", does it exist "+(scr_System_Serializer.current.GetByNameOrID_StatsDerivedBase(Base.maxSensitivityStatString) != null));
            var stat = Owner.Stats.GetDerivedStat(Base.maxSensitivityStatString);
            if (stat == null) return 0;
            return (int)(stat.FinalValue() * 100);
        }
    }

    [JsonProperty] private float orifice_depth = 0;
    [JsonIgnore] public float Depth
    {
        get { return orifice_depth; }
    }
    [JsonIgnore]
    public float CurrentDepth
    {
        get
        {
            if (this.orifice_depth == 0 || IsArtificial || Owner?.Stats?.SexStimulation == null) return this.orifice_depth;
            float mod = Owner.Stats.SexStimulation.Severity * 0.02f;
            return mod * MaxDepth + (1 - mod) * Depth;
        }
    }
    [JsonIgnore] public float MaxDepth
    {
        get { return orifice_depth * Base.aroused_depthMod; }
    }

    [JsonProperty] private float orifice_size = 0;
    [JsonIgnore] public float Size
    {
        get { if (orifice_size == 0) return 0;
            if (IsArtificial || this.ExpansionSkill == null) return orifice_size;
            return orifice_size * ( 1 + this.ExpansionSkill.GetSkillLevel * 0.1f); }
    }
    [JsonIgnore]
    public float MaxSize
    {
        get { return Size * (Base.stretch_ratio + Base.aroused_stretchMod + (this.SensitivitySkill != null ? this.SensitivitySkill.GetSkillLevel * 0.05f : 0f)); }
    }

    [JsonIgnore]
    public float CurrentSize
    {
        get
        {
            if (Size == 0 || IsArtificial) return Size;

            float mod = (Owner?.Stats?.SexStimulation?.Severity ?? 0) * 0.02f;
            if (needLubrication)
            {
                float lubrication = EffectiveLubrication;
                if (lubrication <= 66) mod *= (0.015f * lubrication);
            }

            return MaxSize * mod + Size * (1 - mod);
           // if (hasTag("arousalExpansion")) modifier += Math.Max(0, Math.Max(Owner.Stats.Lust != null ? Owner.Stats.Lust.Severity : 0, Owner.Stats.Stress != null ? Owner.Stats.Stress.Severity : 0) * 0.2f);

        }
    }

    [JsonIgnore] public bool canDigest
    {
        get
        {
            return hasTag("stomach") || hasTag("anus");
        }
    }

    [JsonIgnore] public bool canBeFucked
    {
        get
        {
            return orifice_depth > 0 && orifice_size > 0;
        }
    }

    [JsonIgnore] public bool canBeStimulated
    {
        get
        {
            return Sensitivity != "";
        }
    }

    [JsonIgnore] public bool canBePenetrated
    {
        get
        {
            return canBeFucked && hasTag("mouth") || hasTag("vagina") || hasTag("womb") || hasTag("urethra") || hasTag("anus") || hasTag("nipple");
        }
    }

    [JsonIgnore] public bool canFuck
    {
        get
        {
            return hasTag("penis") || hasTag("penetration");
        }
    }

    [JsonIgnore] public bool canContain
    {
        get
        {
            return volume_capacity > 0 && Base.tags.Contains("internal");
        }
    }

    [JsonIgnore] public bool canOverflowIn { get { return Base.canOverflowIn; } }
    [JsonIgnore] public bool canOverflowOut { get { return Base.canOverflowOut; } }

    [JsonIgnore] public string overflowOutTag { get { return Base.tag_directionOut; } }
    [JsonIgnore] public string overflowInTag { get { return Base.tag_directionIn; } }

    protected int ownerRefID = -1;
    private Character_Trainable owner = null;
    [JsonIgnore] public Character_Trainable Owner
    {
        get
        {
            if ( owner == null)
            {
                if (ownerRefID < 0) return null;
                owner = scr_System_CampaignManager.current.FindInstanceByID(ownerRefID);
            }
            return owner;
        }
    }

    // contains
    protected List<Item_Instance> contains_cache = null;
    [JsonIgnore] public List<Item_Instance> Contains
    {
        get
        {
            if (contains_cache == null)
            {
                contains_cache = new List<Item_Instance>();
                foreach(var kvp in ContainedRefs_Delays) contains_cache.Add(scr_System_CampaignManager.current.FindItemInstanceByID(kvp.Key));
            }
            return contains_cache;
        }
    }

    public bool HasContent(int i)
    {
        return ContainedRefs_Delays.ContainsKey(i);
    }

    public bool ExtractContent(int i)
    {
        if (ContainedRefs_Delays.TryGetValue(i, out var item))
        {
            ContainedRefs_Delays.Remove(i);
            contains_cache = null;
            return true;
        }
        else return false;
    }

    public bool HasContent(Item_Instance i)
    {
        if (i == null) return false;
        return ContainedRefs_Delays.ContainsKey(i.RefID);
    }

    [JsonIgnore]
    public bool ContainsCum { get
        {
            if (this.Contains == null) return false;
            foreach (var i in this.Contains) if (i is Item_Instance_Cum && i.Comp_Ingestible.amount > 0) return true;
            return false;
        } }

    [JsonProperty] Dictionary<int, int> ContainedRefs_Delays = new Dictionary<int, int>();
    public float volume_capacity = 0;
    [JsonIgnore] public bool containsOverCapacity
    {
        get
        {
            return CurrentlyContained >= MaxCapacity;
        }
    }

    [JsonIgnore]
    public float VolumeCapacity { get
        {
            return this.canContain ? volume_capacity : 0;
        } }

    [JsonIgnore]
    public float CumVolume
    { get
        {
            if (IsArtificial)
            {   // a worn strap-on that ejaculates: its cum organ base's volumeRatio on the wearer's body (as Initialize)
                var cumBase = WornItemComp?.CumOrganBase;
                if (cumBase == null || cumBase.volumeRatio <= 0 || Owner?.Body == null) return 0;
                return (float)Owner.Body.Height / 100f * (float)Owner.Body.Weight * cumBase.volumeRatio;
            }
            return this.canCum && this.volume_capacity > 0 ? this.volume_capacity : 0;
        } }

    /// <summary>The item component of a worn (attached) item organ, null for natural organs and handheld toys.</summary>
    [JsonIgnore] public ItemComponent_BodyInternal WornItemComp
    {
        get
        {
            if (sourceItemRef < 0 || Parent == null || Owner?.Body == null) return null;
            return Owner.Body.ResolveEquip(sourceItemRef)?.Comp_BodyInternal;
        }
    }

    /// <summary>Wearer organ class whose climax makes this worn item organ cum (cumOrganBaseID's sensitivity class), "" = never.</summary>
    [JsonIgnore] public string CumSensitivityClass => WornItemComp?.CumOrganBase?.sensitivityClassString ?? "";

    [JsonIgnore]
    public bool canCum
    {
        get
        {
            return hasTag("penis");
        }
    }

    [JsonIgnore]
    public bool isVisiblyExpanded
    {
        get
        {
            return this.canContain && CurrentlyContained >= VolumeCapacity;
        }
    }
    [JsonIgnore]
    public bool isExtremelyExpanded
    { get
        {
            return this.canContain && CurrentlyContained >= VisiblyExpandedCapacity;
        } }

    internal static bool IsLiquidItem(Item_Instance item)
        => item is Item_Instance_Cum || item?.Comp_Ingestible?.isLiquid == true;

    bool CanExpelItem(Item_Instance item, bool excludeLiquid = false)
    {
        var ing = item?.Comp_Ingestible;
        if (ing == null || !ing.CanBeExpelled) return false;
        if ((excludeLiquid || IsLiquidSealed) && IsLiquidItem(item)) return false;
        return true;
    }

    [JsonIgnore]
    public bool canDeflate
    {
        get
        {
            if (!this.canContain || !isVisiblyExpanded) return false;
            foreach (var item in Contains)
            {
                if (CanExpelItem(item)) return true;
            }
            return false;
        }
    }
    [JsonIgnore]
    public bool canFullyDeflate
    {
        get
        {
            if (!this.canContain) return false;
            foreach (var item in Contains)
            {
                if (CanExpelItem(item)) return true;
            }
            return false;
        }
    }

    /// <summary>Read-only check for a positive removal using the same mode and arithmetic as Deflate.</summary>
    public bool WouldDeflate(bool fullDeflate)
    {
        if (fullDeflate ? !canFullyDeflate : !canDeflate) return false;
        var contents = Contains;
        float expellableTotal = 0f, nonExpellableTotal = InsertedItemsVolume;
        foreach (var item in contents)
        {
            var ing = item.Comp_Ingestible;
            if (ing == null) continue;
            if (CanExpelItem(item)) expellableTotal += ing.amount;
            else nonExpellableTotal += ing.amount;
        }
        if (expellableTotal <= 0f) return false;

        float targetExpellableTotal = fullDeflate ? 0f : Math.Max(0f, VolumeCapacity - nonExpellableTotal);
        float ratio = targetExpellableTotal / expellableTotal;
        foreach (var item in contents)
        {
            var ing = item.Comp_Ingestible;
            if (CanExpelItem(item) && ing.amount - ing.amount * ratio > 0f) return true;
        }
        return false;
    }

    /// <summary>
    /// Proportionally removes expellable content from this part, preserving the pre-expulsion ratio between
    /// expellable items and leaving non-expellable content untouched (fullDeflate forces the expellable target
    /// to 0, otherwise the target is whatever room the visibly-expanded threshold leaves after non-expellable
    /// content). Returns every Item_Instance that left the body: fully-removed items are returned as-is (their
    /// own amount already equals what left); partially-reduced items are split off into a fresh instance holding
    /// exactly the removed amount, so its Print()/amount always reflects what was expelled, never the item's
    /// remaining or original total. Does NOT decide what happens to the returned items (delete vs. drop in
    /// room, etc.) — that's the caller's call.
    /// </summary>
    public List<Item_Instance> Deflate(bool fullDeflate) => DeflateInternal(fullDeflate, excludeLiquid: false, ignoreSelfSeal: false);

    List<Item_Instance> DeflateInternal(bool fullDeflate, bool excludeLiquid, bool ignoreSelfSeal)
    {
        var contents = this.Contains;

        float expellableTotal = 0f, nonExpellableTotal = InsertedItemsVolume;
        for (int i = 0; i < contents.Count; i++)
        {
            var item = contents[i];
            var ing = item.Comp_Ingestible;
            if (ing == null) continue;
            bool expellable = ing.CanBeExpelled && (!IsLiquidItem(item) || (!excludeLiquid && (ignoreSelfSeal || !IsLiquidSealed)));
            if (expellable) expellableTotal += ing.amount;
            else nonExpellableTotal += ing.amount;
        }
        if (expellableTotal <= 0f) return null;

        float targetExpellableTotal = fullDeflate ? 0f : Math.Max(0f, this.VolumeCapacity - nonExpellableTotal);
        float ratio = targetExpellableTotal / expellableTotal;

        List<Item_Instance> expelled = null;
        for (int i = 0; i < contents.Count; i++)
        {
            var item = contents[i];
            var ing = item.Comp_Ingestible;
            if (ing == null || !ing.CanBeExpelled) continue;
            if (IsLiquidItem(item) && (excludeLiquid || (!ignoreSelfSeal && IsLiquidSealed))) continue;

            float newAmount = ing.amount * ratio;
            float removed = ing.amount - newAmount;
            if (removed <= 0f) continue;

            if (expelled == null) expelled = new List<Item_Instance>();

            if (newAmount <= 0.001f)
            {
                // fully removed: the item itself leaves the body, its amount already equals what was removed
                this.ExtractContent(item.RefID);
                expelled.Add(item);
            }
            else
            {
                // partially reduced: the item stays put, a fresh instance is split off holding just the removed amount
                ing.amount = newAmount;
                var splitOff = SplitIngestible(item, removed);
                if (splitOff != null) expelled.Add(splitOff);
            }
        }

        return expelled;
    }

    static Item_Instance SplitIngestible(Item_Instance source, float amount)
    {
        if (source is Item_Instance_Cum cum)
        {
            var newCum = new Item_Instance_Cum(cum.raceID, cum.baseID, cum.templateID, cum.nameOverwrite);
            newCum.CumAmount = amount;
            return newCum;
        }

        var instance = WorldManager.Instantiate(source.BaseID, source.nameOverwrite, 1);
        var ing = instance?.Comp_Ingestible;
        if (ing == null) return null;
        instance.extraTooltip = source.extraTooltip;
        ing.SalivaSourceRefID = source.Comp_Ingestible.SalivaSourceRefID;
        ing.amount = amount;
        return instance;
    }

    [JsonIgnore]
    public float VisiblyExpandedCapacity
    {
        get
        {
            return VolumeCapacity > 0 ? this.VolumeCapacity * Base.visibleExpansionRatio : 0;
        }
    }
    [JsonIgnore] public float MaxCapacity
    {
        get
        {
            var basecap = VolumeCapacity > 0 ? this.VolumeCapacity * Base.maxExpansionRatio : 0;
            if (isPregnant)
            {
                basecap += womb.GetVolumeMod();
            }
            return basecap;
        }
    }

    /// <summary>
    /// Approximated physical volume (ml / cm^3) of this organ or insertable toy from circumference (CurrentSize, cm)
    /// and length (CurrentDepth, cm): (C^2 / (4*pi)) * L * shapeFactor, or Base.fixedPhysicalVolume when set.
    /// </summary>
    [JsonIgnore]
    public float ApproxVolume
    {
        get
        {
            if (Base != null && Base.fixedPhysicalVolume > 0f) return Base.fixedPhysicalVolume;
            float c = CurrentSize;
            float l = CurrentDepth;
            if (c <= 0f || l <= 0f) return 0f;
            float shape = Base != null && Base.volumeShapeFactor > 0f ? Base.volumeShapeFactor : 0.85f;
            return (c * c / (4f * Mathf.PI)) * l * shape;
        }
    }

    /// <summary>
    /// Effective expansion volume (ml / cm^3) for penetration volume-overflow pain: the larger of MaxCapacity and the
    /// cavity's own stretched geometric cylinder volume, so normal penetration into an empty cavity does not trigger
    /// false overflow pain while pre-filled cavities or bulky objects do.
    /// </summary>
    [JsonIgnore]
    public float EffectiveExpansionVolume
    {
        get
        {
            float c = CurrentSize;
            float l = CurrentDepth;
            float geometric = c > 0f && l > 0f ? (c * c / (4f * Mathf.PI)) * l : 0f;
            return Mathf.Max(MaxCapacity, geometric);
        }
    }

    [JsonIgnore]
    public float CurrentlyContained
    {
        get
        {
            float sum = InsertedItemsVolume;
            foreach (var i in Contains)
            {
                if (i?.Comp_Ingestible != null) sum += i.Comp_Ingestible.amount;
            }
            return sum;
        }
    }

    /// <summary>Total approximated physical volume (ml) of non-slot items inserted inside this organ (e.g. vibrating eggs).</summary>
    [JsonIgnore]
    public float InsertedItemsVolume
    {
        get
        {
            if (insertedItemRefs == null || insertedItemRefs.Count == 0 || Owner?.Body == null) return 0f;
            float sum = 0f;
            for (int i = 0; i < insertedItemRefs.Count; i++)
            {
                var item = Owner.Body.ResolveEquip(insertedItemRefs[i]);
                if (item?.Comp_BodyInternal != null) sum += item.Comp_BodyInternal.ApproxVolume;
            }
            return sum;
        }
    }

    [JsonIgnore]
    public float RemainingCapacity
    {
        get
        {
            return VolumeCapacity - CurrentlyContained;
        }
    }
    [JsonIgnore]
    public float RemainingExpandingCapacity
    {
        get
        {
            return VisiblyExpandedCapacity - CurrentlyContained;
        }
    }
    [JsonIgnore]
    public float RemainingMaxCapacity
    {
        get
        {
            return MaxCapacity - CurrentlyContained;
        }
    }

    [JsonIgnore]
    public float MaxCapacityPercentage
    {
        get
        {
            return CurrentlyContained / MaxCapacity;
        }
    }

    [JsonIgnore]
    public float CurrentlyContainedLiquid
    {
        get
        {
            float sum = 0;
            foreach (var i in Contains)
            {
                var ingestible = i?.Comp_Ingestible;
                if (ingestible == null || !ingestible.isLiquid) continue;
                float amount = ingestible.amount;
                if (amount <= 0 || float.IsNaN(amount) || float.IsInfinity(amount)) continue;
                sum = amount > float.MaxValue - sum ? float.MaxValue : sum + amount;
            }
            return sum;
        }
    }

    [JsonIgnore]
    public float MaxCapacityPercentageLiquid
    {
        get
        {
            return CurrentlyContainedLiquid / MaxCapacity;
        }
    }
    [JsonIgnore]
    public float ExpandedCapacityPercentage
    {
        get
        {
            return CurrentlyContained / VisiblyExpandedCapacity;
        }
    }
    [JsonIgnore]
    public float ExpandedCapacityPercentageLiquid
    {
        get
        {
            return CurrentlyContainedLiquid / VisiblyExpandedCapacity;
        }
    }

    [JsonIgnore] public string Sensitivity
    {
        get
        {
            return scr_System_Serializer.current.GetSensitivityStatus(this.Base.sensitivityClassString);
        }
    }
    [JsonIgnore]
    public string traitID
    {
        get
        {
            return this.Base.traitClassString != "" ? this.Base.traitClassString : this.Base.sensitivityClassString;
        }
    }


    [JsonIgnore]
    public Traits SizeTrait
    {
        get
        {
            switch (this.traitID)
            {
                case "B":
                case "P":
                    if (this.Owner == null || this.Owner.Body == null) return null;
                    return this.Owner.Body.GetBodyTrait("trait_Size_" + this.traitID);
                default:return null;
            }
        }
    }

    protected void AddExperience(float amount, List<string> extra = null, ExperienceLog m = null, ISet<string> forbiddenExperienceIDs = null)
    {
        var tags = new List<string>();
        tags.AddRange(this.Base.tags);
        if (extra != null) tags.AddRange(extra);
        if (Owner.Body.isClimaxing(false, true)) tags.Add("climax");
        if (this.Sensitivity != "") tags.Add(this.Sensitivity);
        Owner.Skills.CheckExperienceGain(tags, amount, m, forbiddenExperienceIDs);
    }

    /*
    public bool Ingest_(Item_Instance item, ExperienceLog m = null, bool forceFill = false, List<BodyInternal_Instance> fillHistory = null)
    {
        if (!this.canContain) return false;
        var comp = item.Comp_Ingestible;

        bool isCum = item is Item_Instance_Cum;
        if (isCum)
        {
            var com = item as Item_Instance_Cum;
            if (!com.experienceTicked)
            {
                com.experienceTicked = true;
                int exp = Math.Abs((int)(comp.amount / 10)) + 1;

                AddExperience(comp.amount, new List<string>() { "cum" }, m);

                if (cumStimulation != 0)
                {
                    string s = Sensitivity;
                    if (s != "") Owner.Stats.AddOrModStatus(s, comp.amount * cumStimulation);
                }
            }
        }


        if (!isCum || forceFill)
        {
            IngestInternal(item, m);
            return true;
        }
        else if(RemainingExpandingCapacity >= comp.amount || comp.amount < 1)
        {
            IngestInternal(item, m);
            return true;
        }
        else
        {
            Debug.Log($"{Owner.CallName} {this.DisplayName} ingest {comp.amount} ml, RemainingExpandingCapacity {RemainingExpandingCapacity}, full capacity ingest");

            if (fillHistory == null) fillHistory = new List<BodyInternal_Instance>() { this };
            else fillHistory.Add(this);

            BodyInternal_Instance directionOut = (Base.tag_directionOut == "" || Base.tag_directionOut == "ext") ? null : Owner.Body.GetRandomInternalWithTag(Base.tag_directionOut);
            BodyInternal_Instance directionIn = (Base.tag_directionIn == "" || Base.tag_directionIn == "ext") ? null : Owner.Body.GetRandomInternalWithTag(Base.tag_directionIn);

            if (directionIn != null && directionIn != this && directionIn.canContain && !fillHistory.Contains(directionIn) && directionIn.Ingest(item, m, forceFill, fillHistory)) return true;
            else if (RemainingMaxCapacity >= comp.amount)
            {
                IngestInternal(item, m);
                return true;
            }
            else
            {
                if (RemainingMaxCapacity >= 1)
                {
                    var newcap = Math.Min(RemainingMaxCapacity, comp.amount);
                    if (item is Item_Instance_Cum)
                    {
                        var cum = item as Item_Instance_Cum;
                        // copied by race / father ref: an ownerless load (strap-on cumRaceID) keeps its race
                        Item_Instance_Cum newitem = WorldManager.Instantiate(cum.raceID, cum.baseID, cum.templateID, cum.nameOverwrite);
                        newitem.ownerRefID = cum.ownerRefID;
                        newitem.CumAmount = newcap;
                        IngestInternal(newitem, m);
                    }
                    else
                    {
                        Item_Instance newitem = WorldManager.Instantiate(item.BaseID, item.nameOverwrite, item.Count);
                        newitem.Comp_Ingestible.amount = newcap;
                        IngestInternal(newitem, m);
                    }
                    comp.amount -= newcap;
                }

                if (directionOut != null && directionOut != this && directionOut.canContain && !fillHistory.Contains(directionOut) && directionOut.Ingest(item, m, forceFill, fillHistory)) return true;
                else return false;
            }
            
            if (RemainingExpandingCapacity >= 1)
            {
                var newcap = Math.Min(RemainingExpandingCapacity, comp.amount);
                if (item is Item_Instance_Cum)
                {
                    var cum = item as Item_Instance_Cum;
                    Item_Instance_Cum newitem = WorldManager.Instantiate(cum.raceID, cum.baseID, cum.templateID, cum.nameOverwrite);
                    newitem.ownerRefID = cum.ownerRefID;
                    newitem.Comp_Ingestible.amount = newcap;
                    IngestInternal(newitem, m);
                }
                else
                {
                    Item_Instance newitem = WorldManager.Instantiate(item.BaseID, item.nameOverwrite, item.Count);
                    newitem.Comp_Ingestible.amount = newcap;
                    IngestInternal(newitem, m);
                }
                comp.amount -= newcap;
                return false;
            }
        }

    }*/

    // ── New ingest logic (standalone for testing, replaces Ingest once verified) ──────────────
    // Non-cum: always ingests. Cum phases:
    //   1. Fits in expanding capacity → ingest here.
    //   2. Try directionIn (same expanding-capacity rule, recursive).
    //   3. directionIn exhausted → fits in max capacity → ingest here.
    //   4. Over max capacity → ingest here, push existing cum out via directionOut.
    public bool Ingest(Item_Instance item, ExperienceLog m = null, bool forceFill = false, List<BodyInternal_Instance> fillHistory = null, bool ignoreClimaxAppend = false, ISet<string> forbiddenExperienceIDs = null, bool internalProduction = false)
    {
        if (!this.canContain) return false;
        if (!internalProduction && IsLiquidSealed && IsLiquidItem(item)) return false;
        var comp = item.Comp_Ingestible;

        if (item.BaseID == ItemComponent_Ingestible.SalivaItemID && hasTag("stomach")
            && comp?.SalivaSourceRefID is int sourceRefID && sourceRefID >= 0 && Owner?.RefID == sourceRefID)
        {
            scr_System_CampaignManager.current.Unregister(item);
            return true;
        }

        bool isCum = item is Item_Instance_Cum;
        if (isCum)
        {
            var com = item as Item_Instance_Cum;
            if (!com.experienceTicked)
            {
                com.experienceTicked = true;
                AddExperience(comp.amount, new List<string>() { "cum" }, m, forbiddenExperienceIDs);
                if (cumStimulation != 0)
                {
                    string s = Sensitivity;
                    if (s != "") Owner.Stats.AddOrModStatus(s, comp.amount * cumStimulation);
                }
            }
        }

        // Non-cum and forced fills bypass all capacity checks.
        if (!isCum)
        {
            IngestInternal(item, ignoreClimaxAppend ? null : m);
            return true;
        }

        // ── Cum routing ──────────────────────────────────────────────────────────
        if (fillHistory == null) fillHistory = new List<BodyInternal_Instance>() { this };
        else if (!fillHistory.Contains(this)) fillHistory.Add(this);

        // Phase 1: fits within expanding capacity.
        if (RemainingExpandingCapacity >= comp.amount || comp.amount < 1)
        {
            IngestInternal(item, ignoreClimaxAppend ? null : m);
            return true;
        }

        // Phase 2: push inward, same expanding-capacity rule.
        BodyInternal_Instance dirIn = (Base.tag_directionIn == "" || Base.tag_directionIn == "ext")
            ? null : Owner.Body.GetRandomInternalWithTag(Base.tag_directionIn);

        if (dirIn != null && dirIn != this && dirIn.canContain && !dirIn.IsLiquidSealed && !fillHistory.Contains(dirIn))
        {
            if (dirIn.Ingest(item, m, false, fillHistory, ignoreClimaxAppend: ignoreClimaxAppend, forbiddenExperienceIDs: forbiddenExperienceIDs)) return true;
        }

        // Phase 3: directionIn chain exhausted — try max capacity.
        if (RemainingMaxCapacity >= comp.amount)
        {
            IngestInternal(item, ignoreClimaxAppend ? null : m);
            return true;
        }

        // Phase 4: over max capacity — push existing cum out first, then ingest new load.
        float overflow4 = comp.amount - RemainingMaxCapacity;
        Debug.Log($"[Ingest] {Owner.CallName} {DisplayName}: over max capacity ({CurrentlyContained:F1}/{MaxCapacity:F1}), pushing {overflow4:F1}ml of existing cum out.");
        PushCumOverflowOut(overflow4, m, fillHistory);
        IngestInternal(item, ignoreClimaxAppend ? null : m);
        return true;
    }

    // Extracts amountToPush of existing cum from this organ (each father's share alike) and routes it outward via
    // directionOut; a direction leading out of the body (ext, or vagina -> clit) spills it (SpillToOutside: trace +
    // floor). Called BEFORE ingesting the new item so the new load is never displaced. Non-cum contents are never touched.
    private void PushCumOverflowOut(float amountToPush, ExperienceLog m, List<BodyInternal_Instance> fillHistory)
    {
        if (amountToPush <= 0f) return;

        BodyInternal_Instance dirOut = FlowTarget(Base.tag_directionOut);
        bool outside = dirOut == null && LeadsOutside(Base.tag_directionOut);
        if (dirOut == null && !outside) return;
        if (outside && IsLiquidSealed) return;
        if (dirOut != null && (dirOut.IsLiquidSealed || (fillHistory != null && fillHistory.Contains(dirOut)))) return;

        // not the static flow buffer: IngestAtMaxCapacity can come back here for the next organ out
        var pushed = new List<Item_Instance_Cum>();
        if (TakeCum(amountToPush, pushed) <= 0f) return;

        if (outside)
        {
            for (int i = 0; i < pushed.Count; i++) SpillToOutside(pushed[i]);
            return;
        }

        if (fillHistory == null) fillHistory = new List<BodyInternal_Instance>();
        fillHistory.Add(dirOut);
        for (int i = 0; i < pushed.Count; i++) dirOut.IngestAtMaxCapacity(pushed[i], m, fillHistory);
    }

    /// <summary>
    /// Pushes the cum above MaxCapacity out through directionOut, organ by organ, until it spills out of the body
    /// (womb -> vagina -> floor + trace). Ingest alone only pushes out cum that was already here, so one load bigger than
    /// the organ stays inside whole; call this after it when the overflow should leave (console wombAddSperm* allowExpel).
    /// </summary>
    public void SettleOverflow(ExperienceLog m = null, List<BodyInternal_Instance> fillHistory = null)
    {
        if (!this.canContain) return;
        float over = CurrentlyContained - MaxCapacity;
        if (over <= 0.001f) return;
        if (fillHistory == null) fillHistory = new List<BodyInternal_Instance>();
        if (!fillHistory.Contains(this)) fillHistory.Add(this);

        var dirOut = FlowTarget(Base.tag_directionOut);
        bool alreadyVisited = dirOut != null && fillHistory.Contains(dirOut);
        PushCumOverflowOut(over, m, fillHistory);
        if (dirOut != null && !alreadyVisited) dirOut.SettleOverflow(m, fillHistory);
        Owner?.Body?.NotifyInternalsContentChange();
    }

    // Used by PushCumOverflowOut to route pushed cum through the directionOut chain.
    // Accepts up to MaxCapacity; if still over, cascades further out.
    // Does not re-tick experience — pushed items are already accounted for.
    private void IngestAtMaxCapacity(Item_Instance item, ExperienceLog m, List<BodyInternal_Instance> fillHistory)
    {
        if (!this.canContain) return;
        if (!fillHistory.Contains(this)) fillHistory.Add(this);

        var comp = item.Comp_Ingestible;
        if (RemainingMaxCapacity >= comp.amount)
        {
            IngestInternal(item, m);
            return;
        }

        // Still over max — push existing cum out first, then accept.
        float overflow = comp.amount - RemainingMaxCapacity;
        PushCumOverflowOut(overflow, m, fillHistory);
        IngestInternal(item, m);
    }
    // ────────────────────────────────────────────────────────────────────────────

    protected void IngestInternal(Item_Instance i, ExperienceLog m = null)
    {
        var comp = i.Comp_Ingestible;

        if (comp != null && m != null && i is Item_Instance_Cum)
        {
            var cum = (i as Item_Instance_Cum);
            if (cum != null && cum.Owner != null)
            {
                m.AppendClimaxMSG(cum.Owner.RefID,
                    LocalizeDictionary.QueryThenParse("experience_sex_cumtainer_single")
                        .Replace("$partname$", this.DisplayNameFull)
                        .Replace("$amount$", $"{comp.amount.ToString("N0")}"));
            }
            else if (cum != null)
            {
                m.AppendClimaxMSG(owner.RefID,
                    LocalizeDictionary.QueryThenParse("experience_sex_cumtainer_ownerless")
                        .Replace("$partname$", this.DisplayNameFull)
                        .Replace("$amount$", $"{comp.amount.ToString("N0")}")
                        .Replace("$sourcename$", cum.DisplayName));
            }
        }

        UtilityEX.ApplyOnConsume(this, comp.OnUseEffects);
        var method = comp == null ? null : comp.GetIngestMethod(this.Base.tags);
        if (comp != null)
        {
            string key = method != null && method.ingestionMsgString != "" ? method.ingestionMsgString :
                    comp.isLiquid ? Base.memory_ingest_liquid : Base.memory_ingest_solid;
            if (key != "")
            {
                string memstring = LocalizeDictionary.QueryThenParse(key);
                memstring = memstring.Replace("$itemname$", i.DisplayName).Replace("$amount$", comp.isLiquid ? comp.amount.ToString("F1") : i.Count.ToString());

                var memInst2 = new MemInstance(new List<int>() { Owner.RefID }, new List<string>(), "", -1, -1, false, Memory_Response.Accept, Memory_Attitude.None, memstring);
                Owner.Memory.AddEntry(memInst2, null, -1, true);
            }
        }

        if (i is Item_Instance_Cum)
        {
            var cum = i as Item_Instance_Cum;
            foreach (var kvpair in Contains)
            {
                if (kvpair is Item_Instance_Cum && (kvpair as Item_Instance_Cum).Merge(cum))
                {
                    return;
                }
            }
        }
        else if (comp != null && comp.isLiquid)
        {
            // Liquids of the same kind combine into one stomach entry instead of each sitting as its
            // own separately-timed ContainedRefs_Delays entry and digesting in parallel. canMergeComp
            // (unlike canStackWith) doesn't require identical amount/addons, since the whole point here
            // is combining two differently-digested/possibly-doctored amounts - MergeLiquid handles
            // rescaling addons and summing amount correctly.
            foreach (var kvpair in Contains)
            {
                if (kvpair.canMergeComp(i))
                {
                    kvpair.Comp_Ingestible.MergeLiquid(comp);
                    scr_System_CampaignManager.current.Unregister(i);
                    return;
                }
            }
        }
        else if (i.Stackable)
        {
           // Debug.Log("Tryingest item ["+i.DisplayName+"] stackable!");
            foreach(var kvpair in Contains)
            {
                if (kvpair.BaseID == i.BaseID && kvpair.DisplayName == i.DisplayName)
                {
                    //consumed = true;
                    kvpair.Comp_Ingestible.amount += comp.amount;
                    scr_System_CampaignManager.current.Unregister(i);
                    return;
                }
            }
        }

       // if (!contain.ContainsKey(kvp.Key)) DigestDelays.Add(kvp.Key, Utility.RandVariation(method.digestDelay, method.digestDelayVariation));
        this.ContainedRefs_Delays.Add(i.RefID, method == null ? 0 : (int)Utility.RandVariation(method.digestDelay, method.digestDelayVariation));
        contains_cache = null;
    }

    private string OwnerName
    {
        get
        {
            if (Owner != null) return Owner.FirstName;
            else return "";
        }
    }
    private string OwnerRace
    {
        get
        {
            if (Owner != null) return Owner.Race.DisplayName;
            else return "";
        }
    }

    [JsonIgnore] public string customDisplayName = "";
    [JsonIgnore] public string DisplayName
    {
        get
        {
            if (!string.IsNullOrEmpty(customDisplayName)) return customDisplayName;
            if (sourceItemRef >= 0)
            {
                var item = Owner?.Body?.ResolveEquip(sourceItemRef)
                    ?? scr_System_CampaignManager.current?.FindItemInstanceByID(sourceItemRef);
                if (item != null) return item.DisplayName;
            }
            return Base.DisplayName;
        }
    }

    string _displayNameFull = string.Empty;
    [JsonIgnore] public string DisplayNameFull { get { 
            if (_displayNameFull == string.Empty)
            {
                _displayNameFull = LocalizeDictionary.QueryThenParse("bodyPart_Fulldisplayname")
                    .Replace("$name$", OwnerName)
                    .Replace("$part$", DisplayName);
            }
            return _displayNameFull; } }

    [JsonIgnore] public string Tooltip
    {
        get
        {
            return String.Format(Base.Tooltip, OwnerRace);
        }
    }

    public bool hasTag(string tag)
    {
        return Base.tags.Contains(tag);
    }


    public bool hasAnyTag(List<string> tag)
    {
        return Utility.ListContainsLoose(Base.tags, tag);// Base.tags.Contains(tag);
    }
    [JsonIgnore] public int sortOrder
    {
        get { return Base.sortOrder; }
    }

    public Item_Instance Cum(float amount = 1, ExperienceLog m = null)
    {
        if (!this.canFuck)
        {
            //Owner.Status.AddOrModStatus("chara_status_sex_climax_after", -50);
            //if (m != null) m.AddMessage(Owner.FirstName + " Climaxed!");
            return null;
        }
        else
        {
            // a worn strap-on with cumRaceID shoots that race's semen (no father character), otherwise the owner's
            string cumRaceID = IsArtificial ? WornItemComp?.CumRaceID : null;
            var cumRace = string.IsNullOrEmpty(cumRaceID) ? null : scr_System_Serializer.current.MasterList.humanoid_Races.GetByID(cumRaceID);
            Item_Instance_Cum cum = cumRace != null
                ? WorldManager.Instantiate(cumRaceID, "", "", LocalizeDictionary.QueryThenParse("Item_Instance_Cum_nameOverwrite").Replace("$name$", cumRace.DisplayName))
                : WorldManager.Instantiate(this.owner);
            cum.CumAmount = amount;

            // Owner.Status.AddOrModStatus("chara_status_sex_climax_after", -120);
            //if (m != null) m.AddMessage(Owner.FirstName + " Cum [" + amount + "]ml !");
            return cum;
        }
    }

    [JsonIgnore] public List<BodyPartEquipSlot> availableSlots { get { return Base.AvailableSlots; } }
    [JsonIgnore] public List<BodyEquipLayer> equipLayers { get { return Base.equipLayers; } }

    /// <summary> coverage of this organ: the parent part's Base.coverSlots (all parent slots if empty). Below 2 = visible </summary>
    public int GetRevealingScore(BodyEquipLayer layer)
    {
        if (Parent == null) return 0;
        var slots = Base.coverSlots != null && Base.coverSlots.Count > 0 ? Base.coverSlots : Parent.availableSlots;
        int score = Parent.GetRevealingScore(layer, slots);
        if (layer == BodyEquipLayer.None && contentsIndex != null
            && contentsIndex.TryGetValue("Skin||Nipples", out int coverID) && coverID != -1
            && (BodyPart_Instance.SimulatedOff == null || !BodyPart_Instance.SimulatedOff.Contains(coverID)))
        {
            var cover = Owner.Body.ResolveEquip(coverID)?.Comp_Equippable;
            if (cover?.CoversNipple == true) score += (int)cover.revealing;
        }
        return score;
    }

    /// <param name="movedTags">if given, the item tags of every item the target actually took are added to it (no duplicates)</param>
    public bool TransferContentTo(BodyInternal_Instance instance, bool fullDeflate, ExperienceLog m = null, List<string> movedTags = null)
    {
        if (instance == null || !instance.canContain) return false;
        bool goingInward = FlowTarget(Base?.tag_directionIn) == instance;
        // Directional sealing: inward transfer (e.g. vagina -> womb, mouth -> stomach) is blocked only if destination
        // is sealed; outward/cross-body transfer is blocked if either end is sealed.
        bool blockLiquid = instance.IsLiquidSealed || (!goingInward && IsLiquidSealed);
        var items = DeflateInternal(fullDeflate, excludeLiquid: blockLiquid, ignoreSelfSeal: goingInward);
        if (items == null || items.Count < 1) return false;

        bool any = false;
        foreach (var item in items)
        {
            Item_Instance_Cum cum = item is Item_Instance_Cum ? item as Item_Instance_Cum : null;

            if (cum != null) cum.experienceTicked = false;

            if (instance.Ingest(item, m, ignoreClimaxAppend : true))
            {
                any = true;
                if (movedTags != null)
                {
                    var itemTags = item.Tags;
                    for (int t = 0; t < itemTags.Count; t++) if (!movedTags.Contains(itemTags[t])) movedTags.Add(itemTags[t]);
                }
            }
            else
            {
                if (cum != null) cum.experienceTicked = true;
                this.IngestInternal(item);
            }
        }
        return any;
    }

    [JsonIgnore] public List<int> EquippedRefIDs
    {
        get
        {
            var v = contentsIndex == null ? new List<int>() : contentsIndex.Values.ToList();
            v.RemoveAll(x => x == -1);
            if (insertedItemRefs != null && insertedItemRefs.Count > 0)
            {
                for (int i = 0; i < insertedItemRefs.Count; i++)
                    if (insertedItemRefs[i] != -1 && !v.Contains(insertedItemRefs[i])) v.Add(insertedItemRefs[i]);
            }
            return v;
        }
    }

    //List<Item_Instance> equippedItems;
    [JsonProperty] Dictionary<string, int> contentsIndex = new Dictionary<string, int>();

    // Only called on a freshly deserialized physical copy. These references belong
    // to the campaign's inventory, contents and active interactions.
    internal void DetachDuelItems()
    {
        foreach (var key in new List<string>(contentsIndex.Keys)) contentsIndex[key] = -1;
        insertedItemRefs = null;
        ContainedRefs_Delays.Clear();
        lastInteactedRefs?.Clear();
    }
    /// <summary>Item RefIDs inserted inside this cavity without occupying its Skin equip slot (e.g. multiple vibrating eggs). Omitted from saves when null/empty.</summary>
    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    internal List<int> insertedItemRefs = null;

    internal bool IsEquipped(int id)
        => id != -1 && ((contentsIndex != null && contentsIndex.ContainsValue(id))
            || (insertedItemRefs != null && insertedItemRefs.Contains(id)));

    bool UsesInternalInsert(ItemComponent_Equippable comp)
        => comp != null && comp.InsertIntoInternal && canContain;

    // ---- organ-scoped stats (ItemComponentTemplate_Equippable.organ_stat_modifiers) ---- //

    /// <summary>Scales the pleasure of every stimulation of this organ (EvaluationPackage.Stimulate).</summary>
    internal const string OrganStat_Pleasure = "organ_pleasure";
    /// <summary>Scales the pain of every stimulation of this organ (EvaluationPackage.Stimulate).</summary>
    internal const string OrganStat_Pain = "organ_pain";

    struct OrganStatEntry
    {
        public bool hasSetMult;
        public double setMult, addMult, addBase;
    }

    /// <summary>Built from the items worn on this organ, never saved; rebuilt when a slot changes or after load.</summary>
    [JsonIgnore] Dictionary<string, OrganStatEntry> _organStats;
    [JsonIgnore] bool _organStatsDirty = true;
    [JsonIgnore] bool _isOccupiedByEquipment;
    [JsonIgnore] bool _isLiquidSealed;

    /// <summary>An item worn on this organ occupies its cavity (blocks penetration) - no allocation.</summary>
    [JsonIgnore] public bool IsOccupiedByEquipment
    {
        get
        {
            if (_organStatsDirty) RebuildOrganStats();
            return _isOccupiedByEquipment;
        }
    }

    /// <summary>
    /// Slot-based cavity conflict (Plan_SexAutoUndress.md): adds the occupiesCavity items worn on this organ in any of
    /// slots (its slot keys, every layer) - once each. Nothing when nothing here occupies (cached IsOccupiedByEquipment).
    /// </summary>
    internal void CollectOccupyingItemsInSlots(List<BodyPartEquipSlot> slots, List<int> result)
    {
        if (contentsIndex == null || Owner?.Body == null || slots == null || equipLayers == null || !IsOccupiedByEquipment) return;
        foreach (BodyEquipLayer layer in equipLayers)
        {
            foreach (var slot in slots)
            {
                if (!availableSlots.Contains(slot)) continue;
                if (!contentsIndex.TryGetValue(layer.ToString() + "||" + slot.ToString(), out int id) || id == -1 || result.Contains(id)) continue;
                var comp = Owner.Body.ResolveEquip(id)?.Comp_Equippable;
                if (comp != null && comp.OccupiesCavity) result.Add(id);
            }
        }
    }

    /// <summary> the slots of this organ an item is worn in (its slot keys holding itemRefID) - once each </summary>
    internal void CollectSlotsOf(int itemRefID, List<BodyPartEquipSlot> result)
    {
        if (contentsIndex == null || equipLayers == null || itemRefID == -1) return;
        foreach (BodyEquipLayer layer in equipLayers)
        {
            foreach (var slot in availableSlots)
            {
                if (result.Contains(slot)) continue;
                if (contentsIndex.TryGetValue(layer.ToString() + "||" + slot.ToString(), out int id) && id == itemRefID) result.Add(slot);
            }
        }
    }

    /// <summary>An item worn on this organ seals its opening against liquid crossing outward or entering from outside - no allocation.</summary>
    [JsonIgnore] public bool IsLiquidSealed
    {
        get
        {
            if (_organStatsDirty) RebuildOrganStats();
            return _isLiquidSealed;
        }
    }

    void RebuildOrganStats()
    {
        _organStatsDirty = false;
        _organStats?.Clear();
        _isOccupiedByEquipment = false;
        _isLiquidSealed = false;
        if (contentsIndex == null || Owner?.Body == null) return;
        List<int> seen = null;
        foreach (var pair in contentsIndex)
        {
            if (pair.Value == -1) continue;
            var comp = Owner.Body.ResolveEquip(pair.Value)?.Comp_Equippable;
            if (comp == null) continue;
            if (comp.OccupiesCavity) _isOccupiedByEquipment = true;
            if (comp.SealsLiquid) _isLiquidSealed = true;
            var mods = comp.OrganStatModifiers;
            if (mods == null || mods.Count == 0) continue;
            // an item in two slots of this organ counts once
            seen ??= new List<int>();
            if (seen.Contains(pair.Value)) continue;
            seen.Add(pair.Value);
            foreach (var mod in mods)
            {
                if (mod == null || string.IsNullOrEmpty(mod.statID)) continue;
                if (mod.valueType != Stat_Modifier_Type.number)
                {
                    Debug.LogError($"organ_stat_modifiers [{mod.statID}] on item {pair.Value}: only number values are supported");
                    continue;
                }
                _organStats ??= new Dictionary<string, OrganStatEntry>();
                _organStats.TryGetValue(mod.statID, out var entry);
                switch (mod.type)
                {
                    case Stat_Modifier.StatMod_Type.addMult: entry.addMult += mod.ValueFloat; break;
                    case Stat_Modifier.StatMod_Type.addBase: entry.addBase += mod.ValueFloat; break;
                    case Stat_Modifier.StatMod_Type.setMult: entry.hasSetMult = true; entry.setMult = mod.ValueFloat; break;
                    default:
                        Debug.LogError($"organ_stat_modifiers [{mod.statID}]: type {mod.type} not supported (addMult / setMult / addBase)");
                        continue;
                }
                _organStats[mod.statID] = entry;
            }
        }
    }

    /// <summary>value with this organ's scoped modifiers of statID: value * (setMult or 1, + addMult) + addBase - no allocation.</summary>
    internal double OrganStat(string statID, double value)
    {
        if (_organStatsDirty) RebuildOrganStats();
        if (_organStats == null || !_organStats.TryGetValue(statID, out var entry)) return value;
        return value * ((entry.hasSetMult ? entry.setMult : 1.0) + entry.addMult) + entry.addBase;
    }

    /// <summary>The items worn on this organ, each once (UI).</summary>
    internal void GetWornItems(List<Item_Instance> into)
    {
        if (contentsIndex == null || Owner?.Body == null) return;
        foreach (var pair in contentsIndex)
        {
            if (pair.Value == -1) continue;
            var item = Owner.Body.ResolveEquip(pair.Value);
            if (item != null && !into.Contains(item)) into.Add(item);
        }
    }

    /// <summary>This organ's combined scoped modifiers as text, one per stat ("Pleasure +20%", "Pain +3") (UI).</summary>
    internal void DescribeOrganStats(List<string> into)
    {
        if (_organStatsDirty) RebuildOrganStats();
        if (_organStats == null) return;
        foreach (var pair in _organStats)
        {
            var entry = pair.Value;
            string name = LocalizeDictionary.QueryThenParse(pair.Key);
            double mult = (entry.hasSetMult ? entry.setMult : 1.0) + entry.addMult;
            var parts = new List<string>(2);
            if (Math.Abs(mult - 1.0) > 0.0001) parts.Add($"{((mult - 1.0) * 100.0).ToString("+0.#;-0.#")}%");
            if (Math.Abs(entry.addBase) > 0.0001) parts.Add(entry.addBase.ToString("+0.##;-0.##"));
            if (parts.Count > 0) into.Add($"{name} {String.Join(" ", parts)}");
        }
    }

    /// <summary>One stimulation of this organ: its worn items' pleasure / pain modifiers (EvaluationPackage.Stimulate).</summary>
    internal void ApplyScopedStimulation(ref double pleasure, ref double pain)
    {
        pleasure = OrganStat(OrganStat_Pleasure, pleasure);
        pain = OrganStat(OrganStat_Pain, pain);
    }

    /// <summary>An item worn on this organ has any of these equip tags (ItemComponent_Equippable.equipTags) - no allocation.</summary>
    internal bool WearsEquipTag(List<string> tags)
    {
        if (tags == null || tags.Count < 1 || contentsIndex == null || Owner?.Body == null) return false;
        foreach (var pair in contentsIndex)
        {
            if (pair.Value == -1) continue;
            var comp = Owner.Body.ResolveEquip(pair.Value)?.Comp_Equippable;
            if (comp == null) continue;
            var equipTags = comp.equipTags;
            for (int i = 0; i < tags.Count; i++)
                if (equipTags.Contains(tags[i])) return true;
        }
        return false;
    }

    internal int GetSkinEquipment(string slotKey)
        => contentsIndex != null && contentsIndex.TryGetValue(slotKey, out int id) ? id : -1;

    /// <summary>
    /// Return -1 fail, return 0 success return 1+ swapped gear
    /// </summary>
    /// <param name="itemRefID"></param>
    /// <param name="forceEquip"></param>
    /// <returns></returns>
    public bool EquipItem(Item_Instance item, ref List<BodyPartEquipSlot> slots, bool forceEquip = false, bool preserveProtected = false)
    {
        var comp = item.Comp_Equippable;
        if (UsesInternalInsert(comp))
        {
            bool matches = false;
            foreach (var slot in comp.equipSlot)
                if (availableSlots.Contains(slot)) { matches = true; break; }
            if (!matches) return false;
            insertedItemRefs ??= new List<int>(2);
            if (!insertedItemRefs.Contains(item.RefID)) insertedItemRefs.Add(item.RefID);
            _organStatsDirty = true;
            Parent?.ClearEquipCache();
            Owner?.Body?.ClearEquipCaches();
            return true;
        }
        bool equipped = false;
        EnsureSlotKeys();

        for (int i = slots.Count - 1; i >= 0; i--)
        {
            var slot = slots[i];
            string Tuple = comp.equipLayer.ToString() + "||" + slot.ToString();
            /// CODE START
            if (contentsIndex.ContainsKey(Tuple))
            {
                if (contentsIndex[Tuple] == -1)
                {
                    contentsIndex[Tuple] = item.RefID;
                    // equip success
                    equipped = true;
                    slots.Remove(slot);
                }
                else if (contentsIndex[Tuple] != -1 && contentsIndex[Tuple] != item.RefID && forceEquip == true)
                {
                    var returnVal = contentsIndex[Tuple];
                    if (preserveProtected && !Owner.Body.CanReplaceOutfitEquipment(returnVal)) continue;
                    Owner.UnequipItem(returnVal);
                    if (contentsIndex[Tuple] != -1) continue;
                    contentsIndex[Tuple] = item.RefID;
                    // replace equipped
                    equipped = true;
                    slots.Remove(slot);
                }
            }
            /// CODE END
        }
        if (equipped) _organStatsDirty = true;
        return equipped;
    }

    /// <summary>
    /// Adds the equip keys (layer||slot) the organ's definition lists but this instance's saved table lacks - slots
    /// added to a definition later (e.g. Penis) then work on existing characters without re-initializing the organ.
    /// </summary>
    void EnsureSlotKeys()
    {
        if (contentsIndex == null || Base == null || equipLayers == null || availableSlots == null) return;
        foreach (BodyEquipLayer layer in equipLayers)
            foreach (BodyPartEquipSlot slot in availableSlots)
            {
                var key = layer.ToString() + "||" + slot.ToString();
                if (!contentsIndex.ContainsKey(key)) contentsIndex.Add(key, -1);
            }
    }

    /// <summary>
    /// Mirrors EquipItem(item) without changing anything: true if this organ would take the item;
    /// replaces = that would displace another item.
    /// </summary>
    public bool PreviewEquip(Item_Instance item, out bool replaces, bool preserveProtected = false)
    {
        replaces = false;
        var comp = item.Comp_Equippable;
        if (comp == null || contentsIndex == null) return false;
        if (UsesInternalInsert(comp))
        {
            foreach (var slot in comp.equipSlot)
                if (availableSlots.Contains(slot)) return true;
            return false;
        }
        EnsureSlotKeys();
        if (preserveProtected && !Owner.Body.CanFitOutfitMainSlots(item, contentsIndex)) return false;
        bool equipped = false, unequip = false, displaces = false;
        foreach (var slot in comp.equipSlot)
        {
            string Tuple = comp.equipLayer.ToString() + "||" + slot.ToString();
            if (contentsIndex.TryGetValue(Tuple, out var current))
            {
                if (current == -1) equipped = true;
                else if (current != item.RefID)
                {
                    equipped = true;
                    displaces = true;
                }
            }
            else
            {
                if (equipped) unequip = true;
                equipped = false;
            }
        }
        if (unequip) equipped = false;
        replaces = equipped && displaces;
        return equipped;
    }

    /// <summary>Carries this "Layer||Slot" key as a main equip slot on this organ.</summary>
    internal bool HasMainKey(string key)
    {
        EnsureSlotKeys();
        return contentsIndex != null && contentsIndex.ContainsKey(key);
    }

    /// <summary>The item worn on this "Layer||Slot" main key, -1 when free.</summary>
    internal int GetMainRef(string key)
        => contentsIndex != null && contentsIndex.TryGetValue(key, out int id) ? id : -1;

    /// <summary>Wears the item on this "Layer||Slot" main key (multi-slot equipping spanning body part + organ).</summary>
    internal void SetMainRef(string key, int itemRefID, ItemComponent_Equippable comp = null)
    {
        EnsureSlotKeys();
        if (contentsIndex == null || !contentsIndex.ContainsKey(key)) return;
        contentsIndex[key] = itemRefID;
        _organStatsDirty = true;
        Parent?.ClearEquipCache();
        if (comp != null && comp.PushLiquidInwardRatio > 0f) PushLiquidInwardOnEquip(comp.PushLiquidInwardRatio);
    }

    public bool EquipItem(Item_Instance item, bool forceEquip = false, bool preserveProtected = false)
    {
        var comp = item.Comp_Equippable;
        if (UsesInternalInsert(comp))
        {
            bool matches = false;
            foreach (var slot in comp.equipSlot)
                if (availableSlots.Contains(slot)) { matches = true; break; }
            if (!matches) return false;
            insertedItemRefs ??= new List<int>(2);
            if (!insertedItemRefs.Contains(item.RefID)) insertedItemRefs.Add(item.RefID);
            _organStatsDirty = true;
            Parent?.ClearEquipCache();
            Owner?.Body?.ClearEquipCaches();
            return true;
        }
        bool equipped = false;
        bool unequip = false;
        EnsureSlotKeys();
        if (preserveProtected && !Owner.Body.CanFitOutfitMainSlots(item, contentsIndex)) return false;

        foreach(var slot in comp.equipSlot)
        {
            string Tuple = comp.equipLayer.ToString() + "||" + slot.ToString();
            /// CODE START
            if (contentsIndex.ContainsKey(Tuple))
            {
                if (contentsIndex[Tuple] == -1)
                {
                    contentsIndex[Tuple] = item.RefID;
                    // equip success
                    equipped = true;
                }
                else if (contentsIndex[Tuple] == item.RefID)
                {
                    // do nothing
                }
                else
                {
                    var returnVal = contentsIndex[Tuple];
                    Owner.UnequipItem(returnVal);
                    if (contentsIndex[Tuple] != -1)
                    {
                        if (equipped) unequip = true;
                        equipped = false;
                        continue;
                    }
                    contentsIndex[Tuple] = item.RefID;
                    // replace equipped
                    equipped = true;
                }
            }
            else
            {
                if (equipped) unequip = true;
                equipped = false;
            }
            /// CODE END
        }

        if (unequip)
        {
            UnequipItem(item.RefID);
            equipped = false;
        }

        _organStatsDirty = true;
        if (equipped && comp.PushLiquidInwardRatio > 0f) PushLiquidInwardOnEquip(comp.PushLiquidInwardRatio);
        return equipped;
    }

    /// <summary>
    /// On inserting a cavity-occupying device configured with pushLiquidInwardRatio, pushes up to that share of
    /// existing cum inward (e.g. vagina -> womb) if directionIn can contain and is not sealed.
    /// </summary>
    void PushLiquidInwardOnEquip(float ratio)
    {
        if (!canContain || Base == null || ratio <= 0f) return;
        float cum = FlowableCum;
        if (cum < MinFlowAmount) return;
        var inOrgan = FlowTarget(Base.tag_directionIn);
        if (inOrgan == null || inOrgan.IsLiquidSealed) return;
        float room = inOrgan.RemainingMaxCapacity;
        if (room < MinFlowAmount) return;
        float toMove = Math.Min(cum * Math.Min(1f, ratio), room);
        if (toMove >= MinFlowAmount) MoveCumTo(inOrgan, toMove);
    }

    public int EquipItemDirect(int itemRefID, BodyPartEquipSlot slot, BodyEquipLayer layer)
    {
        int returnval = -1;

        string Tuple = layer.ToString() + "||" + slot.ToString();
        if (contentsIndex.ContainsKey(Tuple))
        {
            if (contentsIndex[Tuple] == -1)
            {
                contentsIndex[Tuple] = itemRefID;
            }
            else
            {
                returnval = contentsIndex[Tuple];
                if (returnval != itemRefID)
                {
                    Owner.UnequipItem(returnval);
                    if (contentsIndex[Tuple] == -1) contentsIndex[Tuple] = itemRefID;
                }
            }
            // organ slots feed the body's EquippedItemRefs cache
            Owner?.Body?.ClearEquipCaches();
            _organStatsDirty = true;
        }
        return returnval;
    }
    public bool UnequipItem(int itemRefID)
    {
        /// CODE START
        bool returnVal = false;

        List<string> removeList = new List<string>();
        if (contentsIndex.ContainsValue(itemRefID))
        {
            foreach (var pair in contentsIndex)
            {
                if (pair.Value == itemRefID)
                {
                    removeList.Add(pair.Key);
                    returnVal = true;
                    //contentsIndex[pair.Key] = -1;
                    //equippedRefIDs.Remove(itemRefID);
                }
            }
        }

        foreach (string i in removeList)
        {
            contentsIndex[i] = -1;
        }

        if (insertedItemRefs != null && insertedItemRefs.Remove(itemRefID))
        {
            returnVal = true;
            if (insertedItemRefs.Count == 0) insertedItemRefs = null;
        }

        if (returnVal) _organStatsDirty = true;
        return returnVal;
        /// CODE END
    }

    /// <summary> the item in a slot, resolved through the owner's body (registered items and virtual outfit pieces) </summary>
    public bool TryGetEquip(out Item_Instance value, BodyEquipLayer i, BodyPartEquipSlot j)
    {
        value = null;
        var v = GetEquip(i, j);
        if (v != -1 && Owner != null && Owner.Body != null) value = Owner.Body.ResolveEquip(v);
        return value != null;
    }

    public int GetEquip(BodyEquipLayer i, BodyPartEquipSlot j)
    {
        string Tuple = i.ToString() + "||" + j.ToString();
        if (contentsIndex.ContainsKey(Tuple)) return contentsIndex[Tuple];
        else return -1;
    }

    public void Stimulate(ref List<string> ownerTags, ref int pleasureTotal, ref double pleasure, ref double pain)
    {
        string sensitivity = Sensitivity;
        bool Maso = false;
        ownerTags.AddRange(Base.tags);

        //Debug.Log("Stimulating body part " + this.DisplayName);
        if (sensitivity != "")
        {
            if (Maso) pleasure += pain;
            else pleasure -= pain * 2;

            ownerTags.Add(Sensitivity);

            //int i = Math.Min((int)pleasure, MaxSensitivity - (int)Owner.Stats.GetStatusSeverityByStringMatch(sensitivity));
            Owner.Stats.AddOrModStatus(sensitivity, (float)pleasure, -1);
            Owner.Body.NotifyStimulated();
            //Debug.Log(debug);
            pleasureTotal += (int)pleasure;
        }
        else
        {
            pleasure = 0;
            pain = 0;
        }
    }
}

public class Sexperience
{
    public Dictionary<string, float> expTables = new Dictionary<string, float>();

    // targetref (can be null)
    // target (fetch from ref) 
    // time date location (map, room, DateTime -> date, hour minute)
    // com and variantID (displayname)
    // others (sleeping? threatened?)
}

// global sexp : best sex, worst sex, most sex, 
// global sexp based on whole sex session
