using System.Collections.Generic;

public class COM_Sex : COM
{
    new public bool COMRepeat = true;

    internal static bool IsPenetrationCOM(COM com)
        => com != null && (com.comTags.Contains("penetration")
            || (com.ParentCOM != null && com.ParentCOM.comTags.Contains("penetration")));

    /// <summary>
    /// True if actor has no penetrable organ matching bodyTags (e.g. penis/hand side), or at least one matching
    /// penetrable organ is not occupied by equipment. Zero allocation.
    /// </summary>
    internal static bool HasUnoccupiedPenetrableOrgan(Character_Trainable actor, List<string> bodyTags)
    {
        if (actor?.Body == null || bodyTags == null || bodyTags.Count < 1) return true;
        var internals = actor.Body.Internals;
        bool sawPenetrable = false;
        for (int i = 0; i < internals.Count; i++)
        {
            var organ = internals[i];
            if (!organ.canBePenetrated || !organ.hasAnyTag(bodyTags)) continue;
            sawPenetrable = true;
            if (!organ.IsOccupiedByEquipment) return true;
        }
        return !sawPenetrable;
    }

    protected override bool ValidateCondition(List<string> tooltip, List<Character_Trainable> doers,
        List<Character_Trainable> receivers, COM com, out bool hardlock, COM_Variant variant = null,
        int actorCountMult = 1, I_IsJobGiver jobFaction = null, ActionPackage p = null)
    {
        if (!base.ValidateCondition(tooltip, doers, receivers, com, out hardlock, variant, actorCountMult, jobFaction, p))
            return false;
        if (!IsPenetrationCOM(com)) return true;
        var doerTags = com.GetDoerActTags();
        if (doers != null && doerTags != null && doerTags.Count > 0)
        {
            for (int i = 0; i < doers.Count; i++)
                if (!HasUnoccupiedPenetrableOrgan(doers[i], doerTags))
                {
                    if (tooltip != null && !scr_UpdateHandler.current.Updating)
                        tooltip.Add(LocalizeDictionary.QueryThenParse("ui_COM_occupiedByEquipment"));
                    return false;
                }
        }
        var recvTags = com.GetReceiverActTags(variant != null && variant.setForce);
        var recvSide = receivers != null && receivers.Count > 0 ? receivers : doers;
        if (recvSide != null && recvTags != null && recvTags.Count > 0)
        {
            for (int i = 0; i < recvSide.Count; i++)
                if (!HasUnoccupiedPenetrableOrgan(recvSide[i], recvTags))
                {
                    if (tooltip != null && !scr_UpdateHandler.current.Updating)
                        tooltip.Add(LocalizeDictionary.QueryThenParse("ui_COM_occupiedByEquipment"));
                    return false;
                }
        }
        return true;
    }

    protected override bool ValidateCondition(List<string> tooltip, Character_Trainable doer, COM com,
        out bool hardlock, COM_Variant variant = null, I_IsJobGiver jobFaction = null, ActionPackage p = null)
    {
        if (!base.ValidateCondition(tooltip, doer, com, out hardlock, variant, jobFaction, p))
            return false;
        if (!IsPenetrationCOM(com)) return true;
        if (!HasUnoccupiedPenetrableOrgan(doer, com.GetDoerActTags())
            || !HasUnoccupiedPenetrableOrgan(doer, com.GetReceiverActTags(variant != null && variant.setForce)))
        {
            if (tooltip != null && !scr_UpdateHandler.current.Updating)
                tooltip.Add(LocalizeDictionary.QueryThenParse("ui_COM_occupiedByEquipment"));
            return false;
        }
        return true;
    }

    public bool ValidateActorLength(ref List<string> tooltip, int doerRefID, int receiverRefID, List<string> doerTag = null, List<string> receiverTag = null)
    {
        return ValidateActorLength(ref tooltip, new List<int>() { doerRefID }, new List<int>() { receiverRefID }, doerTag, receiverTag);     

    }

    public bool ValidateActorLength(ref List<string> tooltip, List<int> doerRefIDs, List<int> receiverRefIDs, List<string> doerTag = null, List<string> receiverTag = null)
    {
        int minDoer = -1, maxReceiver = -1;
        float minDoerLength = 99f, maxReceiverLength = 0f;

        if (doerTag == null) doerTag = requirements.requirement.doerBodyTags;
        foreach (int id in doerRefIDs)
        {
            Character_Trainable c = scr_System_CampaignManager.current.FindInstanceByID(id);
            if (c?.Body == null) continue;
            var internals = c.Body.Internals;
            for (int i = 0; i < internals.Count; i++)
            {
                var doer = internals[i];
                if (!doer.hasAnyTag(doerTag)) continue;
                if (doer.canFuck)
                {
                    if (doer.CurrentDepth < minDoerLength)
                    {
                        minDoerLength = doer.CurrentDepth;
                        minDoer = id;
                    }
                }
                else if (doer.canBePenetrated && !doer.IsOccupiedByEquipment)
                {
                    if (doer.CurrentDepth > maxReceiverLength)
                    {
                        maxReceiverLength = doer.CurrentDepth;
                        maxReceiver = id;
                    }
                }
            }
        }

        if (receiverTag == null) receiverTag = requirements.requirement.receiverBodyTags;

        foreach (int id in receiverRefIDs)
        {
            Character_Trainable c = scr_System_CampaignManager.current.FindInstanceByID(id);
            if (c?.Body == null) continue;
            var internals = c.Body.Internals;
            for (int i = 0; i < internals.Count; i++)
            {
                var receiver = internals[i];
                if (!receiver.hasAnyTag(receiverTag)) continue;
                if (receiver.canFuck)
                {
                    if (receiver.CurrentDepth < minDoerLength)
                    {
                        minDoerLength = receiver.CurrentDepth;
                        minDoer = id;
                    }
                }
                else if (receiver.canBePenetrated && !receiver.IsOccupiedByEquipment)
                {
                    if (receiver.CurrentDepth > maxReceiverLength)
                    {
                        maxReceiverLength = receiver.CurrentDepth;
                        maxReceiver = id;
                    }
                }
            }
        }

        if (minDoer != -1 && maxReceiver != -1)
        {
            if (minDoerLength <= maxReceiverLength) tooltip.Add("Command invalid: penis length below requirement");
            return minDoerLength > maxReceiverLength;
        }

        return false;

    }

    public override string PreEvaluate(Job sourceJob, List<Character_Trainable> doers, List<Character_Trainable> receivers, ActionPackage p = null)
    {
        string tooltip = "";
        if (requirements.requirement.doerBodyTags.Count < 1) return "";
        if (requirements.requirement.receiverBodyTags.Count < 1) return "";
        if (!comTags.Contains("penetration")) return "";

        int variant = GetValidVariant(sourceJob, doers, receivers, p: p);

        float doer_depth = -1f;
        float doer_size = -1f;
        float receiver_depth = 99f;
        float receiver_size = 99f;

        foreach (Character_Trainable c in doers)
        {
            var ii = c.Body.GetRandomInternalWithTag(Utility.GetRandomElement(requirements.requirement.doerBodyTags));
            if (ii == null) continue;
            if (ii.CurrentDepth > doer_depth) doer_depth = ii.CurrentDepth;
            if (ii.CurrentSize > doer_size) doer_size = ii.CurrentSize;
        }

        if (variant < 0) return "";

        if ((receivers == null || receivers.Count < 1) && variants[variant].requirements.requirement.receiverCount == 0)
        {
            // masturbate
            foreach (Character_Trainable c in doers)
            {
                var ii = c.Body.GetRandomInternalWithTag(Utility.GetRandomElement(requirements.requirement.receiverBodyTags));
                if (ii == null) continue;
                if (ii.CurrentDepth < receiver_depth) receiver_depth = ii.CurrentDepth;
                if (ii.CurrentSize < receiver_size) receiver_size = ii.CurrentSize;
            }
        }
        else
        {
            foreach (Character_Trainable c in receivers)
            {
                var ii = c.Body.GetRandomInternalWithTag(Utility.GetRandomElement(requirements.requirement.receiverBodyTags));
                if (ii == null) continue;
                if (ii.CurrentDepth < receiver_depth) receiver_depth = ii.CurrentDepth;
                if (ii.CurrentSize < receiver_size) receiver_size = ii.CurrentSize;
            }
        }
        if (doer_depth == -1f && doer_size == -1f) return "";
        if (receiver_depth == 99f && receiver_size == 99f) return "";

        if (doer_depth >= receiver_depth)
        {
            string s = "Command [" + ID + "] Receiver might experience pain if penetration is too strong\n";
            if (!tooltip.Contains(s)) tooltip += s;
        }
        if (doer_size >= receiver_size)
        {
            string s = "Command [" + ID + "] Receiver might experience pain due to insufficient orifice size\n";
            if (!tooltip.Contains(s)) tooltip += s;
        }

        return tooltip;
    }

}
