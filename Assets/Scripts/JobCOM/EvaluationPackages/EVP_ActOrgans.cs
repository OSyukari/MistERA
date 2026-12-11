using System.Collections.Generic;

/// <summary>
/// Which organ each side of the act uses. One rule for picking the organ at acceptance (TryRespond) and for predicting
/// it before the pick (permission context), so the two never disagree: an organ wearing an empty condom
/// (SingleUseEquipUtility.HasEmptyWornContainer) that no other pair is using is preferred; otherwise any organ with the
/// act's body tags, as before.
/// </summary>
public partial class EvaluationPackage
{
    /// <summary>The organs of that side's actor with the act's body tags (the receiver side of a self act is the doer).</summary>
    List<BodyInternal_Instance> ActOrganCandidates(bool doerSide)
    {
        var owner = doerSide ? Doer : (Receiver == null ? Doer : Receiver);
        if (owner == null || targetCOM == null) return new List<BodyInternal_Instance>();
        var tags = doerSide ? targetCOM.GetDoerActTags() : targetCOM.GetReceiverActTags(IsStrongAct);
        var list = owner.Body.GetInternalsWithTags(tags);
        if (AutoUndressUtility.OccupancyApplies(targetCOM, p))
        {
            var itemSex = p as ActionPackage_ItemSex;
            // slot-based cavity conflict: an organ whose slot holds a dildo / plug is out, unless (sex scene) it can come out
            list.RemoveAll(x => IsOccupiedForAct(x, itemSex) && !AutoUndressUtility.CanClearOccupancy(x, p));
        }
        return list;
    }

    static bool IsOccupiedForAct(BodyInternal_Instance organ, ActionPackage_ItemSex itemSex)
        => AutoUndressUtility.IsSlotOccupied(organ) && (itemSex == null || !itemSex.ExemptsOccupiedOrgan(organ));

    /// <summary> the organ PickActOrgan would prefer on that side (a free candidate first), without picking it; null if none </summary>
    BodyInternal_Instance FirstFreeActOrgan(bool doerSide)
    {
        var candidates = ActOrganCandidates(doerSide);
        if (candidates.Count < 1) return null;
        if (AutoUndressUtility.OccupancyApplies(targetCOM, p))
        {
            var itemSex = p as ActionPackage_ItemSex;
            for (int i = 0; i < candidates.Count; i++)
                if (!IsOccupiedForAct(candidates[i], itemSex)) return candidates[i];
        }
        return candidates[0];
    }

    /// <summary>
    /// Sex auto-undress: that side's act organ whose slots hold occupying items the act takes out - the picked organ, or
    /// before the pick the one PickActOrgan would use (unoccupied candidates first). Null when nothing needs taking out.
    /// </summary>
    internal BodyInternal_Instance AutoUndressOccupiedOrgan(bool doerSide)
    {
        if (!AutoUndressUtility.OccupancyApplies(targetCOM, p)) return null;
        var itemSex = p as ActionPackage_ItemSex;
        var current = doerSide ? doerInternal : receiverInternal;
        if (current != null) return IsOccupiedForAct(current, itemSex) ? current : null;
        if (itemSex != null && doerSide) return null;
        var candidates = ActOrganCandidates(doerSide);
        BodyInternal_Instance occupied = null;
        foreach (var organ in candidates)
        {
            if (!IsOccupiedForAct(organ, itemSex)) return null;
            if (occupied == null) occupied = organ;
        }
        return occupied;
    }

    //---- extra doer organs (COM.doerExtraActTags, eg. breast_oral_P: mouth + breast) ----

    /// <summary> base ids of the extra doer organs picked for this act, saved like bodypart_doer </summary>
    public List<string> bodypart_doer_extra = new List<string>();
    [Newtonsoft.Json.JsonIgnore] List<BodyInternal_Instance> _doerExtraInternals = null;

    /// <summary> the doer's organs used together with doerInternal (one per COM.doerExtraActTags tag), never null </summary>
    [Newtonsoft.Json.JsonIgnore] public List<BodyInternal_Instance> doerExtraInternals
    {
        get
        {
            if (_doerExtraInternals == null)
            {
                _doerExtraInternals = new List<BodyInternal_Instance>();
                if (Doer != null && bodypart_doer_extra != null)
                {
                    foreach (var id in bodypart_doer_extra)
                    {
                        var organ = Doer.Body.GetRandomInternalWithBaseID(id);
                        if (organ != null && organ != doerInternal && !_doerExtraInternals.Contains(organ)) _doerExtraInternals.Add(organ);
                    }
                }
            }
            return _doerExtraInternals;
        }
    }

    /// <summary> picks one doer organ per COM.doerExtraActTags tag, other than the primary doer organ (TryRespond) </summary>
    void PickExtraDoerOrgans()
    {
        ClearExtraDoerOrgans();
        if (targetCOM == null || targetCOM.doerExtraActTags.Count < 1 || Doer == null) return;
        foreach (var tag in targetCOM.doerExtraActTags)
        {
            var candidates = Doer.Body.GetInternalsWithTags(new List<string>() { tag });
            candidates.RemoveAll(x => x == doerInternal || bodypart_doer_extra.Contains(x.baseID));
            var pick = Utility.GetRandomElement(candidates);
            if (pick != null) bodypart_doer_extra.Add(pick.baseID);
        }
        _doerExtraInternals = null;
    }

    void ClearExtraDoerOrgans()
    {
        if (bodypart_doer_extra == null) bodypart_doer_extra = new List<string>();
        bodypart_doer_extra.Clear();
        _doerExtraInternals = null;
    }

    //---- part-only sides (arms / legs have no organs) for body traces ----

    /// <summary> base id of the body part a side without an organ touches with (arm / leg), kept for the act </summary>
    public string tracePart_doer = "", tracePart_receiver = "";

    /// <summary> CharaReq.requireSlots of that side (req_Doers / req_Receivers), never null </summary>
    List<BodyPartEquipSlot> GetSideRequireSlots(bool doerSide)
    {
        var req = targetCOM?.requirements?.requirement;
        var slots = req == null ? null : (doerSide ? req.req_Doers : req.req_Receivers)?.requireSlots;
        return slots ?? new List<BodyPartEquipSlot>();
    }

    /// <summary>
    /// What touches on that side for body traces: its organ, else a body part with that side's body tags - and one of its
    /// requireSlots when set (finger COMs: an arm with Hand) - random once, then kept for the act. Null when neither exists.
    /// </summary>
    I_TraceHolder GetTraceSide(bool doerSide)
    {
        var organ = doerSide ? doerInternal : receiverInternal;
        if (organ != null) return organ;
        var owner = doerSide ? Doer : (Receiver == null ? Doer : Receiver);
        if (owner == null || targetCOM == null) return null;
        string saved = doerSide ? tracePart_doer : tracePart_receiver;
        if (!string.IsNullOrEmpty(saved))
        {
            var kept = owner.Body.GetRandomPartWithBaseID(saved);
            if (kept != null) return kept;
        }
        var tags = doerSide ? targetCOM.requirements.requirement.doerBodyTags : targetCOM.requirements.requirement.receiverBodyTags;
        if (tags == null || tags.Count < 1) return null;
        var slots = GetSideRequireSlots(doerSide);
        var part = Utility.GetRandomElement(owner.Body.Body.FindAll(x => x.Base != null && Utility.ListContainsLoose(x.Base.tags, tags)
            && (slots.Count < 1 || x.availableSlots.Exists(slots.Contains))));
        if (part == null) return null;
        if (doerSide) tracePart_doer = part.Base.ID;
        else tracePart_receiver = part.Base.ID;
        return part;
    }

    /// <summary>
    /// Body traces of one executed round (Plan_BodyTraces.md 5.1): every doer organ (primary + extras) and the receiver
    /// side leave their matching traces on each other, on the marked side's requireSlots when set.
    /// </summary>
    void LeaveContactTraces(COM com, bool isForce)
    {
        if (com == null) return;
        var keywords = com.GetTraceKeywords(isForce, Doer);
        if (keywords == null || keywords.Count < 1) return;
        var receiverSide = GetTraceSide(false);
        if (receiverSide == null) return;

        var doerSides = new List<I_TraceHolder>();
        var primary = GetTraceSide(true);
        if (primary != null) doerSides.Add(primary);
        foreach (var extra in doerExtraInternals) doerSides.Add(extra);

        var doerSlots = GetSideRequireSlots(true);
        var receiverSlots = GetSideRequireSlots(false);
        var slotsOnReceiver = receiverSide is BodyInternal_Instance rArt && rArt.IsArtificial ? null : receiverSlots;
        foreach (var doerSide in doerSides)
        {
            // extra doer organs (breast_oral_P breast) and artificial toy organs (COM_SexToy uses requireSlots: ["Hand"]
            // for the holding hand, not the toy's trace slot) use their own TraceSlots instead of requireSlots
            var slotsOnDoer = doerSide == primary && !(doerSide is BodyInternal_Instance dArt && dArt.IsArtificial) ? doerSlots : null;
            TraceUtility.LeaveContactTraces(doerSide, receiverSide, keywords, slotsOnReceiver);
            TraceUtility.LeaveContactTraces(receiverSide, doerSide, keywords, slotsOnDoer);
        }
    }

    /// <summary>The candidates wearing an empty condom that no other pair's act in this job is using.</summary>
    List<BodyInternal_Instance> ProtectedFreeOrgans(List<BodyInternal_Instance> candidates)
    {
        var result = candidates.FindAll(x => SingleUseEquipUtility.HasEmptyWornContainer(x));
        if (result.Count > 0) result.RemoveAll(IsOrganUsedByOtherPair);
        return result;
    }

    /// <summary>
    /// Used by an EP of another AP in this job between a different pair. The same pair's other APs do not count:
    /// a repeat's predecessor still holds the organ it is about to continue with.
    /// </summary>
    bool IsOrganUsedByOtherPair(BodyInternal_Instance organ)
    {
        if (p == null || job == null) return false;
        foreach (var ap in job.OngoingPackages)
        {
            if (ap == null || ap == Package) continue;
            foreach (var ep in ap.ListEP)
            {
                if (ep == null || ep == this || IsSamePair(ep)) continue;
                if (ep.doerInternal == organ || ep.receiverInternal == organ) return true;
            }
        }
        return false;
    }

    bool IsSamePair(EvaluationPackage other)
    {
        return (other.DoerRef == DoerRef && other.ReceiverRef == ReceiverRef) || (other.DoerRef == ReceiverRef && other.ReceiverRef == DoerRef);
    }

    /// <summary>
    /// Condom check at the start of a real round of a penetration act (ActionPackage.Request, the repeat branch of
    /// Execute), before its permission request and acceptance: a filled condom on either side's organ (the chosen one,
    /// else every candidate) comes off - discarded via SingleUseEquipUtility - so the act now counts as unprotected.
    /// </summary>
    internal void TakeOffFilledBeforePenetration(MessageCollect m)
    {
        if (targetCOM == null) return;
        bool penetration = targetCOM.comTags.Contains("penetration")
            || (targetCOM.ParentCOM != null && targetCOM.ParentCOM.comTags.Contains("penetration"));
        if (!penetration) return;
        foreach (bool doerSide in new[] { true, false })
        {
            var current = doerSide ? doerInternal : receiverInternal;
            var organs = current != null ? new List<BodyInternal_Instance>() { current } : ActOrganCandidates(doerSide);
            foreach (var organ in organs)
                if (!organ.IsArtificial) SingleUseEquipUtility.TakeOffFilled(organ, m, job?.ParentRoom);
        }
    }

    /// <summary>Picks that side's organ for the act (TryRespond, when none is chosen yet).</summary>
    BodyInternal_Instance PickActOrgan(bool doerSide)
    {
        if (p is ActionPackage_ItemSex itemSex)
        {
            if (doerSide)
            {
                var item = itemSex.ResolveSourceItem();
                var bodyComp = item?.Comp_BodyInternal;
                if (bodyComp != null)
                {
                    sexToyItemRef = item.RefID;
                    var organ = bodyComp.GetOrCreateInternal(item.RefID);
                    if (organ != null)
                    {
                        organ.AttachToOwner(Doer, item.RefID);
                        return organ;
                    }
                }
                return null;
            }
            var pinned = itemSex.ResolveTargetOrgan();
            if (pinned != null)
                return pinned;
        }
        if (targetCOM is COM_SexToy toyCOM && ((doerSide && toyCOM.toyActsAsDoer) || (!doerSide && !toyCOM.toyActsAsDoer)))
        {
            // a fit event's preparation act uses the toy being fitted (ActionPackage.presetToyItemRef)
            int pinnedToy = sexToyItemRef >= 0 ? sexToyItemRef : p != null ? p.presetToyItemRef : -1;
            var item = pinnedToy >= 0
                ? scr_System_CampaignManager.current?.FindItemInstanceByID(pinnedToy)
                : toyCOM.FindUnequippedToy(job, p?.doer, p?.receiver, p?.Master);
            var bodyComp = item?.Comp_BodyInternal;
            if (bodyComp != null)
            {
                sexToyItemRef = item.RefID;
                // first use in this scene of a toy from storage: noted in that faction's daily report
                if (job is Job_Sex_Group sexJob && sexJob.RegisterActiveSexToy(item, -1))
                    ItemUseNoteUtility.NoteInPlace(item, job, p?.doer, p?.receiver, p?.Master, Doer, targetCOM.DisplayName());
                var organ = bodyComp.GetOrCreateInternal(item.RefID);
                if (organ != null)
                {
                    organ.AttachToOwner(doerSide ? Doer : (Receiver ?? Doer), item.RefID);
                    return organ;
                }
            }
            return null;
        }
        var candidates = ActOrganCandidates(doerSide);
        // occupied organs are kept only for auto-undress: use a free one when there is one
        if (AutoUndressUtility.OccupancyApplies(targetCOM, p))
        {
            var itemSexPick = p as ActionPackage_ItemSex;
            var free = candidates.FindAll(x => !IsOccupiedForAct(x, itemSexPick));
            if (free.Count > 0) candidates = free;
        }
        if (p != null && p.devicePulseOrgan != null && candidates.Contains(p.devicePulseOrgan))
            return p.devicePulseOrgan;
        // an act allowed by an equipped item instead of its prerequisite act (nipple ring, a _noSex copy): use that organ
        var alternativeTags = ParentlessAlternativeTags(doerSide);
        if (alternativeTags != null)
        {
            var equipped = candidates.FindAll(x => x.WearsEquipTag(alternativeTags));
            if (equipped.Count > 0) return Utility.GetRandomElement(equipped);
        }
        var protectedOrgans = ProtectedFreeOrgans(candidates);
        return Utility.GetRandomElement(protectedOrgans.Count > 0 ? protectedOrgans : candidates);
    }

    /// <summary>
    /// That side's equip tags of RequireExisting's alternative when this act runs without a prerequisite act (no
    /// upgrade parent suspended for it - e.g. the _noSex copy of an upgrade); null otherwise.
    /// </summary>
    List<string> ParentlessAlternativeTags(bool doerSide)
    {
        if (targetCOM == null || p == null || p.upgradeResumeAct != null) return null;
        var own = targetCOM.VariantAt(p.COMVariantID)?.requirements.requireExisting;
        var tags = own == null ? null : doerSide ? own.orEquipTags_doer : own.orEquipTags_receiver;
        if (tags == null || tags.Count < 1)
            tags = doerSide ? targetCOM.requirements.requireExisting.orEquipTags_doer : targetCOM.requirements.requireExisting.orEquipTags_receiver;
        return tags != null && tags.Count > 0 ? tags : null;
    }

    /// <summary>
    /// That side's organ in this act wears an empty condom: the chosen organ if there is one, else whether PickActOrgan
    /// will choose such an organ.
    /// </summary>
    bool IsActOrganProtected(bool doerSide)
    {
        var current = doerSide ? doerInternal : receiverInternal;
        if (current != null) return !current.IsArtificial && SingleUseEquipUtility.HasEmptyWornContainer(current);
        var candidates = ActOrganCandidates(doerSide);
        candidates.RemoveAll(x => x.IsArtificial);
        return ProtectedFreeOrgans(candidates).Count > 0;
    }
}
