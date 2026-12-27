using System;
using System.Collections.Generic;
using Newtonsoft.Json;

public class ActionPackage_Social : ActionPackage
{
    public const string COM_Apologize = "com_interaction_apologize";
    public const string COM_TalkHobby = "com_interaction_talk_hobby";
    public const string COM_Compliment = "com_interaction_compliment";
    public const string COM_Tease = "com_interaction_tease";
    public const string COM_DemandObey = "com_interaction_demand_obey";

    public ActionPackage_Social() : base()
    {
    }

    public ActionPackage_Social(Job job, COM targetCOM, List<int> doer, List<int> receiver, int masterRef)
        : base(job, targetCOM, doer, receiver, masterRef)
    {
    }

    [JsonIgnore]
    public override bool AllowJoining => false;

    protected override ActionPackage CopyPackage()
    {
        var copy = new ActionPackage_Social(job, targetCOM, DoerRefs, ReceiverRefs, masterRef);
        copy.SetVariantID(this.validVariant);
        copy.LoggedBegin = this.LoggedBegin;
        copy.duration = this.duration;
        copy.CollectCopy(this);
        return copy;
    }

    /// <summary>
    /// True when the player should be offered Apologize (which replaces casual Chat) toward a hostile NPC
    /// who either has a recent negative memory involving the player or holds Badwill toward them.
    /// </summary>
    public static bool ShouldShowApologize(Character_Trainable doer, Character_Trainable receiver)
    {
        if (doer == null || receiver == null || doer.RefID != 0 || receiver.RefID == 0) return false;
        if (receiver.Relationships == null || !receiver.Relationships.IsHostileAttitude()) return false;

        if (receiver.Memory != null && receiver.Memory.HasRecentNegativeMemoryWith(doer.RefID, TimeSpan.FromHours(24)))
            return true;

        var rel = receiver.Relationships.PeekRelationshipWith(doer);
        return rel != null && rel.Badwill > 0f;
    }

    static bool RoomHasRecreationFurniture(Room_Instance room)
    {
        if (room == null) return false;
        int count = room.FurnitureCount;
        for (int i = 0; i < count; i++)
        {
            var f = room.GetFurniture(i);
            if (f == null) continue;
            if (f.FurnitureBase != null && f.FurnitureBase.Tags != null && f.FurnitureBase.Tags.Contains("recreation"))
                return true;
            if (f.JobGiver != null && f.JobGiver.HasAvailableCOMwithCOMTags("recreation"))
                return true;
        }
        return false;
    }

    protected override bool PreEvaluate()
    {
        if (!base.PreEvaluate()) return false;

        if (doer == null || doer.Count != 1 || receiver == null || receiver.Count != 1)
        {
            isValid = false;
            return false;
        }

        var d = doer[0];
        var r = receiver[0];
        if (d == null || r == null || r.Relationships == null)
        {
            isValid = false;
            return false;
        }

        switch (targetCOM.ID)
        {
            case COM_Apologize:
                if (!ShouldShowApologize(d, r) || r.Relationships.BehaviorInCooldown("apologize_cd_" + d.RefID))
                {
                    isValid = false;
                    return false;
                }
                break;

            case COM_TalkHobby:
            {
                int currentHour = scr_System_Time.current != null ? scr_System_Time.current.getCurrentTime().Hour : 0;
                if (r.FactionManager != null && r.FactionManager.IsOnWorkShift(currentHour))
                {
                    isValid = false;
                    return false;
                }
                if (r.CurrentJob != null && r.CurrentJob.hasActivePackgeWithTag(r.RefID, "job"))
                {
                    isValid = false;
                    return false;
                }
                if (r.Relationships.BehaviorInCooldown("hobby_chat_cd_" + d.RefID))
                {
                    isValid = false;
                    return false;
                }
                bool hasContext = RoomHasRecreationFurniture(PackageRoom ?? r.CurrentRoom)
                    || (r.FactionManager != null && r.FactionManager.GetEffectiveBooking() != null)
                    || (r.Skills != null && r.Skills.HasAnyKnowledge());
                if (!hasContext)
                {
                    isValid = false;
                    return false;
                }
                break;
            }

            case COM_Compliment:
            {
                if (r.Relationships.BehaviorInCooldown("compliment_cd_" + d.RefID))
                {
                    isValid = false;
                    return false;
                }
                bool hasRecentContext = r.Memory != null
                    && (r.Memory.HasRecentPositiveOrActivityMemory(TimeSpan.FromHours(2))
                        || r.Memory.HasRecentOutfitOrShowerMemory(TimeSpan.FromHours(2)));
                if (!hasRecentContext)
                {
                    isValid = false;
                    return false;
                }
                break;
            }

            case COM_Tease:
            {
                var rel = r.Relationships.PeekRelationshipWith(d);
                if (rel == null || rel.Goodwill < 10f || r.Relationships.IsHostileAttitude())
                {
                    isValid = false;
                    return false;
                }
                break;
            }

            case COM_DemandObey:
            {
                if (d.RefID != 0 || r.RefID == 0)
                {
                    isValid = false;
                    return false;
                }
                string attId = r.GetCurrentAttitude()?.ID;
                bool intimidatedOrAfraid = r.Relationships.HasIntimidatedPressure(d)
                    || attId == "character_attitude_afraid"
                    || attId == "character_attitude_terrified";
                if (!intimidatedOrAfraid)
                {
                    isValid = false;
                    return false;
                }
                break;
            }
        }

        return true;
    }

    bool HasD20Success()
    {
        if (ListEP == null || ListEP.Count == 0) return false;
        for (int i = 0; i < ListEP.Count; i++)
        {
            var ep = ListEP[i];
            if (ep == null) continue;
            if (ep.Response == Memory_Response.Failure || ep.Response == Memory_Response.CriticalFailure) return false;
        }
        return true;
    }

    protected override void Execution(MessageCollect m = null, List<Action> eventCollector = null)
    {
        base.Execution(m, eventCollector);

        if (targetCOM == null || doer == null || doer.Count < 1 || receiver == null || receiver.Count < 1) return;
        var d = doer[0];
        var r = receiver[0];
        if (d == null || r == null || r.Relationships == null) return;

        var exp = (m ?? this.job?.m)?.exp;

        switch (targetCOM.ID)
        {
            case COM_Apologize:
                if (executeSuccessful)
                {
                    r.Relationships.IncreaseRelationshipWith(d.RefID, RelationshipScoreType.Badwill, -8f, exp);
                    r.Memory?.SoftenRecentNegativeMemoriesWith(d.RefID, TimeSpan.FromHours(24));
                    r.Relationships.BehaviorCooldown("apologize_cd_" + d.RefID, 2, 0);
                    r.Relationships.NotifyAttitudeRoundPending();
                    r.Relationships.FinalizeAttitudeRound();
                }
                break;

            case COM_TalkHobby:
                if (executeSuccessful)
                {
                    r.Relationships.IncreaseRelationshipWith(d.RefID, RelationshipScoreType.Goodwill, 4f, exp);
                    r.Relationships.BehaviorCooldown("hobby_warmed_" + d.RefID, 2, 0);
                    r.Relationships.BehaviorCooldown("hobby_chat_cd_" + d.RefID, 2, 0);
                }
                break;

            case COM_Compliment:
            {
                r.Relationships.BehaviorCooldown("compliment_cd_" + d.RefID, 3, 0);
                if (executeSuccessful)
                {
                    var rel = r.Relationships.FindRelationshipWith(d);
                    bool outfitOrShower = r.Memory != null && r.Memory.HasRecentOutfitOrShowerMemory(TimeSpan.FromHours(2));
                    bool lowSelfEsteem = r.Stats != null && r.Stats.HasTrait("trait_SelfEsteem_low");
                    float extraGoodwill = lowSelfEsteem ? 2f : 0f;

                    if (outfitOrShower)
                    {
                        r.Relationships.IncreaseRelationshipWith(d.RefID, RelationshipScoreType.Goodwill, 4f + extraGoodwill, exp);
                        if (rel != null && rel.CanBeAttractedTo)
                            r.Relationships.IncreaseRelationshipWith(d.RefID, RelationshipScoreType.Desire, 2f, exp);
                    }
                    else
                    {
                        r.Relationships.IncreaseRelationshipWith(d.RefID, RelationshipScoreType.Trust, 3f + (lowSelfEsteem ? 1f : 0f), exp);
                        r.Relationships.IncreaseRelationshipWith(d.RefID, RelationshipScoreType.Goodwill, 3f + extraGoodwill, exp);
                    }
                }
                break;
            }

            case COM_Tease:
                if (executeSuccessful && HasD20Success())
                {
                    var rel = r.Relationships.FindRelationshipWith(d);
                    if (rel != null && rel.CanBeAttractedTo)
                        r.Relationships.IncreaseRelationshipWith(d.RefID, RelationshipScoreType.Desire, 5f, exp);
                    r.Relationships.BehaviorCooldown("tease_momentum_" + d.RefID, 1, 0);
                }
                break;

            case COM_DemandObey:
                if (executeSuccessful)
                {
                    r.Relationships.SetIntimidatedPressure(d, 45);
                    r.Relationships.IncreaseRelationshipWith(d.RefID, RelationshipScoreType.Fear, 15f, exp);
                    r.Relationships.IncreaseRelationshipWith(d.RefID, RelationshipScoreType.Badwill, 5f, exp);
                    r.Relationships.SelectAttitude(false);
                }
                break;
        }
    }
}
