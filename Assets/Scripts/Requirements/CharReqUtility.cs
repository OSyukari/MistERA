using System.Collections.Generic;
using UnityEngine;
using System;
using Newtonsoft.Json;

public static class CharaReqUtility
{
    /// <summary>
    /// jobFaction: the faction/party owning the job being validated (Job.FactionOwner). Only COM validation
    /// passes it; requireJobFaction and the JobFaction membertype scope fail without it.
    /// p only exempts explicit event AP stat-cost affordability; all other requirements still apply.
    /// </summary>
    public static bool Validate(CharaReq q, ref List<string> _tooltip, Character_Trainable c, out bool hardlock, I_IsJobGiver jobFaction = null, ActionPackage p = null)
    {
        bool logging = _tooltip != null && (!scr_UpdateHandler.current.Updating || scr_System_CentralControl.current.LogPrefs.DLog_Update);
        hardlock = false;
        bool skipStatCostCheck = p?.IgnoreStatCost == true || p?.OptionalStatCost == true;
        if (!skipStatCostCheck && q.cost_EN != 0 && (c.Stats.Energy.Value - q.cost_EN) < 0)
        {
            if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_missingCost")
                                        .Replace("$name$", c.FirstName)
                                        .Replace("$stat$", c.Stats.Energy.DisplayName)
                                        .Replace("$requirement$", $"{q.cost_EN}")
                                        .Replace("$amount$", $"{c.Stats.Energy.Value}"));
            return false;
        }

        if (!skipStatCostCheck && q.cost_ST != 0 && (c.Stats.Stamina.Value - q.cost_ST) < 0)
        {
            if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_missingCost")
                                        .Replace("$name$", c.FirstName)
                                        .Replace("$stat$", c.Stats.Stamina.DisplayName)
                                        .Replace("$requirement$", $"{q.cost_ST}")
                                        .Replace("$amount$", $"{c.Stats.Stamina.Value}"));
            return false;
        }

        if (q.BodyTags.Count > 0 && !c.Body.HasBodyTag(q.BodyTags, includeArtificial: true))
        {
            if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_missingBodypart")
                                        .Replace("$name$", c.FirstName)
                                        .Replace("$bodytags$", String.Join(" ",q.BodyTags)));
            hardlock = true;
            return false;
        }
        bool slotReq = q.requireSlots != null && q.requireSlots.Count > 0;
        if (slotReq && c.Body.GetSlotHolders(q.BodyTags, q.requireSlots).Count < 1)
        {
            if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_missingBodypart")
                                        .Replace("$name$", c.FirstName)
                                        .Replace("$bodytags$", String.Join(" ", q.BodyTags) + " (" + String.Join("/", q.requireSlots) + ")"));
            hardlock = true;
            return false;
        }
        if (q.requireFertileWomb && !ReproductionUtility.HasFertileWomb(c))
        {
            if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_requireFertileWomb")
                                        .Replace("$name$", c.FirstName));
            hardlock = true;
            return false;
        }

        if (q.requireExtremeInflatedBodyTags.Count > 0)
        {
            var list = c.Body.GetInternalsWithTags(q.requireExtremeInflatedBodyTags);
            if (list == null || list.Count < 1)
            {
                if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_missingBodypart")
                            .Replace("$name$", c.FirstName)
                            .Replace("$bodytags$", String.Join(" ", q.requireExtremeInflatedBodyTags)));
                return false;
            }
            bool result = false;
            foreach (var i in list)
            {
                if (i.isExtremelyExpanded) result = true;
            }
            if (!result) 
            {
                if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_missingExtremeInflate")
                                .Replace("$name$", c.FirstName)
                                .Replace("$bodytags$", String.Join(" ", q.requireExtremeInflatedBodyTags)));
                return false;
            }
        }
        if (q.requireInflatedBodyTags.Count > 0)
        {
            var list = c.Body.GetInternalsWithTags(q.requireInflatedBodyTags);
            if (list == null || list.Count < 1)
            {
                if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_missingBodypart")
                            .Replace("$name$", c.FirstName)
                            .Replace("$bodytags$", String.Join(" ", q.requireInflatedBodyTags)));
                return false;
            }
            bool result = false;
            foreach (var i in list)
            {
                if (i.isVisiblyExpanded) result = true;
            }
            if (!result)
            {
                if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_missingInflate")
                                .Replace("$name$", c.FirstName)
                                .Replace("$bodytags$", String.Join(" ", q.requireInflatedBodyTags)));
                return false;
            }
        }

        // a device fit event's insertion act: the device is already in, under the clothes (ActionPackage.IgnoreCoverage)
        if (q.minRevealingScore != -1 && (p == null || !p.IgnoreCoverage))
        {
            var score = CoverageScore(q, c);
            // in a sex scene the act may take the covering pieces off itself (AutoUndressUtility, Plan_SexAutoUndress.md)
            if (score > q.minRevealingScore && !AutoUndressUtility.TryClearCoverage(q, c, p, logging ? _tooltip : null))
            {
                if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_missingRevealing")
                                .Replace("$name$", c.FirstName)
                                .Replace("$bodytags$", String.Join(" ", q.BodyTags))
                                .Replace("$requirement$",$"{q.minRevealingScore}")
                                .Replace("$amount$",$"{score}"));
                return false;
            }
        }

        if (!q.allowPlayer && c.RefID == 0)
        {
            if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_notAllowPlayer"));
            return false;
        }
        if (!q.allowNPC && c.RefID > 0)
        {
            if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_notAllowNPC")
                                .Replace("$name$", c.FirstName));
            return false;
        }
        if (q.requireConscious && c.Stats.isConsciousnessUnconscious)
        {
            if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_requireConscious")
                                .Replace("$name$", c.FirstName));
            return false;
        }
        if (q.requireUnconscious && !c.Stats.isConsciousnessUnconscious)
        {
            if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_requireUnconscious")
                                .Replace("$name$", c.FirstName));
            return false;
        }
        if (q.requireUnrestrained && (c.isRestrained))
        {
            if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_requireUnrestrained")
                                .Replace("$name$", c.FirstName));
            return false;
        }
        if (q.requireAction && !c.canAct)
        {
            if (c.isTimeStopped)
            {
                if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_requireAction_isTimeStopped")
                                    .Replace("$name$", c.FirstName));
                return false;
            }
            else
            {
                if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_requireAction")
                                    .Replace("$name$", c.FirstName));
                return false;
            }
        }
        if (q.requireMovement && !c.canMove)
        {
            if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_requireMovement")
                                .Replace("$name$", c.FirstName));
            return false;
        }
        if (q.requireMovement_ignoreTimestop && !c.canMoveIgnoringTimestop)
        {
            if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_requireMovement")
                                .Replace("$name$", c.FirstName));
            return false;
        }
        if (q.requireNoPrivacyAction && RequestLeaveUtility.IsDoingPrivacyAction(c))
        {
            if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_requireNoPrivacyAction")
                                .Replace("$name$", c.FirstName));
            return false;
        }
        if (q.requireUndressed && !c.isUndressed)
        {
            if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_requireUndressed")
                                .Replace("$name$", c.FirstName));
            return false;
        }
        if (q.requireOutfitChange && (c.Wardrobe == null || !c.Wardrobe.NeedsOutfitChange))
        {
            if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_requireOutfitChange")
                                .Replace("$name$", c.FirstName));
            return false;
        }
        if (q.requireUndressedTags.Count > 0 && c.Body.HasEquipByFilter(q.requireUndressedTags, q.clothingRequirement, q.minRevealingScore))
        {
            if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_requireUndressedTags")
                                .Replace("$name$", c.FirstName)
                                .Replace("$bodytags$", String.Join(" ", q.requireUndressedTags)));
            return false;
        }
        if (q.requireMale && !c.isMale)
        {
            if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_requireMale")
                                .Replace("$name$", c.FirstName));
            return false;
        }
        if (q.requireFemale && !c.isFemale)
        {
            if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_requireFemale")
                                .Replace("$name$", c.FirstName));
            return false;
        }
        //if (q.requireAroused && c.Body.)
        if (q.requireNoTeammate && scr_System_CampaignManager.current.party.Members.Count > 0)
        {
            if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_requireNoTeammate"));
            return false;
        }
        if (q.requireExistingJobwithCOMTag.Count > 0 && (c.CurrentJob == null || !c.CurrentJob.HasAvailableCOMwithCOMTags(q.requireExistingJobwithCOMTag)))
        {
            if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_requireExistingJobwithCOMTag")
                                .Replace("$name$", c.FirstName)
                                .Replace("$tags$", String.Join(" ", q.requireExistingJobwithCOMTag)));
            return false;
        }
        if (q.requireAbsentJobwithCOMTag.Count > 0 && (c.CurrentJob != null && c.CurrentJob.HasAvailableCOMwithCOMTags(q.requireAbsentJobwithCOMTag)))
        {
            if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_requireAbsentJobwithCOMTag")
                                .Replace("$name$", c.FirstName)
                                .Replace("$tags$", String.Join(" ", q.requireAbsentJobwithCOMTag)));
            return false;
        }
        if (q.requireJobFaction != FactionRelation.None && !ValidateJobFaction(q.requireJobFaction, c, jobFaction))
        {
            if (logging)
            {
                string key = q.requireJobFaction == FactionRelation.CurrentActive ? "ui_COM_Requirements_requireSameActiveFaction"
                           : q.requireJobFaction == FactionRelation.Home ? "ui_COM_Requirements_requireHomeFaction"
                           : "ui_COM_Requirements_requireSameFaction";
                _tooltip.Add(LocalizeDictionary.QueryThenParse(key).Replace("$faction$", jobFaction == null ? "-" : jobFaction.FactionDisplayName));
            }
            return false;
        }
        if (q.exceptJobFaction != FactionRelation.None && ValidateJobFaction(q.exceptJobFaction, c, jobFaction))
        {
            if (logging)
            {
                string key = q.exceptJobFaction == FactionRelation.CurrentActive ? "ui_COM_Requirements_exceptSameActiveFaction"
                           : q.exceptJobFaction == FactionRelation.Home ? "ui_COM_Requirements_exceptHomeFaction"
                           : "ui_COM_Requirements_exceptSameFaction";
                _tooltip.Add(LocalizeDictionary.QueryThenParse(key).Replace("$faction$", jobFaction == null ? "-" : jobFaction.FactionDisplayName));
            }
            return false;
        }
        if (q.requireMemberType.Count > 0 && !ValidateMemberType(q.requireMemberType, q.requireMemberTypeScope, c, jobFaction))
        {
            if (logging)
            {
                var names = new List<string>(q.requireMemberType.Count);
                foreach (var id in q.requireMemberType) names.Add(FactionUtility.TryGetMemberType(id, out var mt) && mt != null ? mt.DisplayName : id);
                _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_requireMemberType")
                                    .Replace("$name$", c.FirstName)
                                    .Replace("$memberType$", String.Join("/", names)));
            }
            return false;
        }
        if (q.requireActorBaseID.Count > 0 && !q.requireActorBaseID.Contains(c.BaseID))
        {
            if (logging)
            {
                _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_requireActorBaseID")
                                    .Replace("$name$", c.FirstName)
                                    .Replace("$baseID$", String.Join("/", q.requireActorBaseID)));
            }
            return false;
        }
        if (q.requireActorTags != null && q.requireActorTags.Count > 0)
        {
            for (int i = 0; i < q.requireActorTags.Count; i++)
            {
                if (c.HasActorTag(q.requireActorTags[i])) continue;
                if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_requireActorTags")
                                    .Replace("$name$", c.FirstName)
                                    .Replace("$tags$", String.Join(" ", q.requireActorTags)));
                return false;
            }
        }
        if ((q.requireRaceKeywords != null && q.requireRaceKeywords.Count > 0) || (q.forbidRaceKeywords != null && q.forbidRaceKeywords.Count > 0))
        {
            var raceKeywords = new List<string>();
            Trait_Requirement.GetRaceKeywords(c, raceKeywords);
            if (q.requireRaceKeywords != null && q.requireRaceKeywords.Count > 0 && !q.requireRaceKeywords.Exists(raceKeywords.Contains))
            {
                if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_requireRaceKeywords")
                                    .Replace("$name$", c.FirstName)
                                    .Replace("$race$", c.Race == null ? "-" : c.Race.DisplayName));
                return false;
            }
            if (q.forbidRaceKeywords != null && q.forbidRaceKeywords.Exists(raceKeywords.Contains))
            {
                if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_forbidRaceKeywords")
                                    .Replace("$name$", c.FirstName)
                                    .Replace("$race$", c.Race == null ? "-" : c.Race.DisplayName));
                return false;
            }
        }
        if (q.requireCombat && !c.canFight)
        {
            if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_requireCombat")
                                .Replace("$name$", c.FirstName));
            return false;
        }
        if (q.requireFullHP && c.Stats.HP != null && c.Stats.HP.ValuePercentile < 0.9)
        {
            if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_requireStatFull")
                                .Replace("$name$", c.FirstName)
                                .Replace("$stat$", c.Stats.HP.DisplayName));
            return false;
        }
        if (q.requireMissingHP && (c.Stats.HP == null || c.Stats.HP.ValuePercentile >= 1))
        {
            if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_requireStatNotFull")
                                .Replace("$name$", c.FirstName)
                                .Replace("$stat$", c.Stats.HP.DisplayName));
            return false;
        }
        if (q.requireBedRest && !c.requireBedRest)
        {
            if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_requireBedRest")
                                .Replace("$name$", c.FirstName));
            return false;
        }
        if (q.requireFollowing && !scr_System_CampaignManager.current.party.HasMember(c.RefID))
        {
            if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_requireFollowing")
                                .Replace("$name$", c.FirstName));
            return false;
        }
        if (q.requireNotFollowing && scr_System_CampaignManager.current.party.HasMember(c.RefID))
        {
            if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_requireNotFollowing")
                                .Replace("$name$", c.FirstName));
            return false;
        }
        if (q.requireTimestopped && !c.isTimeStopped)
        {
            if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_requireTimestopped")
                                .Replace("$name$", c.FirstName));
            return false;
        }
        if (q.requireStatusValue != null && q.requireStatusValue.Count > 0)
        {
            foreach (var rsv in q.requireStatusValue)
            {
                if (rsv == null || !rsv.isValid) continue;
                if (!rsv.Validate(c))
                {
                    if (logging) _tooltip.Add(LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_requireStatusValue")
                                        .Replace("$name$", c.FirstName)
                                        .Replace("$status$", rsv.statusID));
                    return false;
                }
            }
        }
        return true;
    }

    /// <summary>
    /// The coverage minRevealingScore is compared against: requireSlots = only those slots' coverage (gloves block a [Hand]
    /// act, sleeves don't), else the BodyTags' coverage. Honours BodyPart_Instance.SimulatedOff.
    /// </summary>
    internal static int CoverageScore(CharaReq q, Character_Trainable c)
    {
        bool slotReq = q.requireSlots != null && q.requireSlots.Count > 0;
        return slotReq ? c.Body.GetMaxRevealingScoreBySlots(q.BodyTags, q.requireSlots, BodyEquipLayer.None)
                       : c.Body.GetMaxRevealingScoreByTags(q.BodyTags, BodyEquipLayer.None);
    }

    public static bool Validate(CharaReq q, ref List<string> _tooltip, List<Character_Trainable> cs, out bool hardlock, I_IsJobGiver jobFaction = null, ActionPackage p = null)
    {
        hardlock = false;
        foreach (var c in cs) if (!Validate(q, ref _tooltip, c, out hardlock, jobFaction, p)) return false;
        return true;
    }
    public static bool Validate(CharaReq q, ref List<string> _tooltip, List<int> actorRefIDs, out bool hardlock, I_IsJobGiver jobFaction = null, ActionPackage p = null)
    {
        var list = new List<Character_Trainable>(actorRefIDs.Count);
        foreach (var i in actorRefIDs)
        {
            list.Add(scr_System_CampaignManager.current.FindInstanceByID(i));
        }
        return Validate(q,ref _tooltip, list, out hardlock, jobFaction, p);
    }

    /// <summary>
    /// Compares job givers by reference, so a party-owned job (camp furniture) is matched against the
    /// party itself rather than its root faction.
    /// </summary>
    public static bool ValidateJobFaction(FactionRelation relation, Character_Trainable c, I_IsJobGiver jobFaction)
    {
        if (relation == FactionRelation.None) return true;
        if (c == null || jobFaction == null) return false;
        var factions = c.FactionManager;
        switch (relation)
        {
            case FactionRelation.Any: return factions.BelongsToJobGiver(jobFaction);
            case FactionRelation.CurrentActive:
                return factions.CurrentActiveJobGiver == jobFaction
                    && (factions.CurrentActiveParty != null || factions.GetEffectiveBooking() == null);
            case FactionRelation.Home: return factions.HomeFactions.Count > 0 && factions.HomeFactions[0] == jobFaction;
            default: return true;
        }
    }

    public static bool ValidateMemberType(List<string> memberTypeIDs, MemberTypeScope scope, Character_Trainable c, I_IsJobGiver jobFaction)
    {
        if (memberTypeIDs == null || memberTypeIDs.Count == 0) return true;
        if (c == null) return false;
        var factions = c.FactionManager;
        switch (scope)
        {
            case MemberTypeScope.CurrentActive:
                return HasMemberType(factions.CurrentActiveMemberType, memberTypeIDs);
            case MemberTypeScope.Home:
                return factions.HomeFactions.Count > 0 && HasMemberType(factions.HomeFactions[0].GetMemberType(c), memberTypeIDs);
            case MemberTypeScope.JobFaction:
                return jobFaction != null && HasMemberType(jobFaction.GetMemberType(c), memberTypeIDs);
            case MemberTypeScope.Any:
            default:
                foreach (var giver in factions.AllJobGivers) if (HasMemberType(giver.GetMemberType(c), memberTypeIDs)) return true;
                return false;
        }
    }

    /// <summary>type is one of memberTypeIDs, or descends from one of them (a listed parent ID covers all its child posts).</summary>
    static bool HasMemberType(MemberType type, List<string> memberTypeIDs)
    {
        return type != null && memberTypeIDs.Exists(id => type.IsOrDescendsFrom(id));
    }

    public static void ApplyCost(CharaReq q, EvaluationPackage m, Character_Trainable c, COM com, bool isDoer, MessageCollect msg)
    //public void ApplyCost(ActionPackage m, Character_Trainable c ,COM com)
    {
        // Only standard AP stat costs (including interaction energy); never undo mechanical aftermath.
        if (c == null || m?.Package?.IgnoreStatCost == true) return;
        bool optionalStatCost = m?.Package?.OptionalStatCost == true;

        //Debug.Log("ApplyCOST for com " + m.targetCOM.DisplayName(m.VariantID) + " on chara " + c.FirstName);
        if (q != null && q.cost_EN != 0f)
        {
            float enCost = optionalStatCost && q.cost_EN > 0f ? Math.Min(c.Stats.Energy.Value, q.cost_EN) : q.cost_EN;
            if (enCost != 0f)
            {
                //Debug.LogError($"EN COST DEDUCTION {q.cost_EN} FROM {m.Package.DisplayName} on {c.FirstName}");
                if (msg != null) msg.exp.AddStats(c.RefID, "stats_derived_extended_energy", -enCost);
                c.Stats.Energy.ModValue(-enCost);
            }
        }
        if (q != null && q.cost_ST != 0f)
        {
            float stCost = optionalStatCost && q.cost_ST > 0f ? Math.Min(c.Stats.Stamina.Value, q.cost_ST) : q.cost_ST;
            if (stCost != 0f)
            {
                if (msg != null) msg.exp.AddStats(c.RefID, "stats_derived_extended_stamina", -stCost);
                c.Stats.Stamina.ModValue(-stCost);
                // sweat: stamina spent fast enough for this round's length leaves traces (TraceDefinition.leaveOnStaminaCost)
                if (com != null && stCost > 0f) TraceUtility.LeaveStaminaTraces(c, stCost, com);
            }
        }

        var tags = (isDoer ? m.ReceiverTargetTag : m.DoerTargetTag);

        if (!tags.Contains("NonInteraction") && !c.Stats.isConsciousnessUnconscious && !c.isTimeStopped)
        {
            int cost = 0;
            if (tags.Contains("unsafe") || tags.Contains("safe"))
            {
                if (tags.Contains("rape"))
                {
                    // getting raped, interaction cost
                    cost = (int)Math.Floor(c.Stats.Energy_InteractionCost / 2f);
                }
                else if (tags.Contains("service"))
                {   // getting serviced or offering service, service cost no matter what
                    cost = (int)Math.Floor(c.Stats.Energy_InteractionCost / 2f);
                }
            }
            else if (tags.Contains("interaction"))
            {
               // Debug.Log($"interaction cost, isdoer {isDoer} tags {String.Join("|",tags)}");
                if (isDoer || !tags.Contains("ignored"))
                {
                    var actorCount = com != null && com.requirements.TreatReceiverAsDoer ? m.Package.Actors.Count - 1 : m.ActorRefs.Count - 1;
                    if (actorCount >= 0) cost = (int)c.Stats.Energy_InteractionCost * actorCount;
                }
            }

            if (cost != 0)
            {
                if (optionalStatCost && cost < 0) cost = -(int)Math.Min(c.Stats.Energy.Value, -cost);
                if (cost != 0)
                {
                    // Debug.Log($"interaction cost {cost} for {String.Join("|", tags)}");
                    //Debug.LogError($"interaction EN COST DEDUCTION {cost} FROM {m.Package.DisplayName} on {c.FirstName}");
                    if (msg != null) msg.exp.AddStats(c.RefID, "stats_derived_extended_energy", cost);
                    c.Stats.Energy.ModValue(cost);
                }
            }
        }
    }
    public static void ApplyCost(CharaReq q, Character_Trainable c, List<string> tooltip = null)
    //public void ApplyCost(ActionPackage m, Character_Trainable c ,COM com)
    {
        if (c == null) return;
        //Debug.Log("ApplyCOST for com " + m.targetCOM.DisplayName(m.VariantID) + " on chara " + c.FirstName);
        var str = new List<string>();
        if (q.cost_EN != 0f)
        {
            if (tooltip != null) str.Add($"{LocalizeDictionary.QueryThenParse("stats_derived_extended_energy")}{(-q.cost_EN).ToString("+0;-#")}");
            //m.m.AddStats(c.RefID, "stats_derived_extended_energy", -q.cost_EN);
           // Debug.LogError($"EN COST DEDUCTION {q.cost_EN} on {c.FirstName}");
            c.Stats.Energy.ModValue(-q.cost_EN);
        }
        if (q.cost_ST != 0f)
        {
            if (tooltip != null) str.Add($"{LocalizeDictionary.QueryThenParse("stats_derived_extended_stamina")}{(-q.cost_ST).ToString("+0;-#")}");
            //m.m.AddStats(c.RefID, "stats_derived_extended_stamina", -q.cost_ST);
            c.Stats.Stamina.ModValue(-q.cost_ST);
        }
        if (tooltip != null && str.Count > 0) tooltip.Add($"{c.CallName}： {String.Join(", ",str)}");
    }
}
