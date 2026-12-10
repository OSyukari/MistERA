using System.Collections.Generic;
using UnityEngine;
public static class ResultCharaUtility
{

    public static void Apply(Result_Character r, EvaluationPackage m, Character_Trainable c, bool isDoer, bool isReceiver, ExperienceLog log)
    {
        if (r.entry_conditions != null && !ValidateCondition(r.entry_conditions, isDoer, isReceiver, m.GetActorAttitude(c.RefID))) return;
        //Debug.Log("COM_Results Result_Character from " + m.Package.targetCOM.displayName + " Apply on " + c.FirstName +" passed condition validation !");
        if (r.entry_results != null) ApplyResult(r.entry_results, m.job.FactionOwner, c, log);
    }

    public static void Apply(Result_Character r, I_IsJobGiver faction, Character_Trainable c, List<string> tooltips = null)
    {
        if (r.entry_conditions != null && !ValidateCondition(r.entry_conditions, true, false, Memory_Attitude.None)) return;
        //Debug.Log("COM_Results Result_Character from " + m.Package.targetCOM.displayName + " Apply on " + c.FirstName +" passed condition validation !");
        if (r.entry_results != null) ApplyResult(r.entry_results, faction, c, null, tooltips);
    }

    public static bool ValidateCondition(Result_Character.Entry_Condition r, bool isDoer, bool isReceiver, Memory_Attitude att)
    {
        //Debug.LogError("Validating EntryCondition isDoer["+ isDoer + "] isReceiver[" + isReceiver + "] attitude[" + att + "]");
        if ((r.applyToDoer && isDoer) || (r.applyToReceiver && isReceiver))
        {

        }
        else return false;
        if (r.attitudeLTE != (int)Memory_Attitude.None && (int)att > r.attitudeLTE) return false;
        if (r.attitudeGTE != (int)Memory_Attitude.None && (int)att < r.attitudeGTE) return false;
        return true;
    }

    public static void ApplyResult(Result_Character.Entry_Result r, I_IsJobGiver jobOwner, Character_Trainable c, ExperienceLog log = null, List<string> tooltips = null)
    {
        int i;
        //Debug.Log("COM_Results Result_Character from " + m.Package.targetCOM.displayName + " Apply on " + c.FirstName + " applying EntryResult "+type);
        switch (r.type)
        {
            case CharaResultType.statMod_ST:
                if (!int.TryParse(r.value, out i) || c.Stats.Stamina == null) break;
                i = c.Stats.Stamina.ModValue(i);
                if (log != null && i != 0) log.AddStats(c.RefID, "stats_derived_extended_stamina", i);
                break;
            case CharaResultType.statMod_EN:
                if (!int.TryParse(r.value, out i) || c.Stats.Energy == null) break;
                i = c.Stats.Energy.ModValue(i);
                if (log != null && i != 0) log.AddStats(c.RefID, "stats_derived_extended_energy", i);
                break;
            case CharaResultType.statMod_HP:
                if (!int.TryParse(r.value, out i) || c.Stats.HP == null) break;
                i = c.Stats.HP.ModValue(i);
                if (log != null && i != 0) log.AddStats(c.RefID, "stats_derived_extended_hp", i);
                break;
            case CharaResultType.statMod_MP:
                if (!int.TryParse(r.value, out i) || c.Stats.MP == null) break;
                i = c.Stats.MP.ModValue(i);
                if (log != null && i != 0) log.AddStats(c.RefID, "stats_derived_extended_mp", i);
                break;
            case CharaResultType.redress:
                //Debug.Log($"{c.FirstName} redress");
                c.Redress();
                break;
            case CharaResultType.changeOutfit:
                if (c.Wardrobe != null) c.Wardrobe.ApplyWanted();
                else c.Redress();
                break;
            case CharaResultType.washTraces:
                if (c.Body != null) c.Body.WashTraces(r.tags);
                break;
            case CharaResultType.undress:
                if (r.tags.Count > 0)
                {
                    if (c.Body == null || c.Body.Body == null) break;
                    c.Body.UndressAllBy(r.tags, r.upToLayer);
                    // undress by part
                    
                }
                else
                {
                    // undress all (above upToLayer, skipping items with keepTags)
                    c.UndressAll(r.upToLayer, keepTags: r.keepTags);
                }
                break;
            default: break;
        }
        if (r.useItemFromTargetInventory != "")
        {
            Item_Instance instance = null;
            if (jobOwner != null) instance = jobOwner.Inventory.RemoveItem(r.useItemFromTargetInventory, c);
            // no command context here (results also run from events / furniture): noted without a purpose
            if (instance != null) ItemUseNoteUtility.Note(jobOwner, c, r.useItemFromTargetInventory, 1, "");
            if (instance != null && instance.Comp_Ingestible != null) c.Body.ConsumeIngestible(instance, r.ingestBodyTag);
            // Debug.Log("Applying COM Result, useItemFromTargetInventory[" + useItemFromTargetInventory + "], factionOwner?[" + (m.job.FactionOwner != null) + "] instance?[" + (instance != null) + "]");
        }
        if (!string.IsNullOrEmpty(r.ingestItemID) && c.Body != null)
        {
            var ingested = WorldManager.Instantiate(r.ingestItemID, "", Mathf.Max(1, r.ingestItemCount));
            if (ingested != null && ingested.Comp_Ingestible != null) c.Body.ConsumeIngestible(ingested, r.ingestBodyTag);
            else Debug.LogError($"Result_Character ingestItemID [{r.ingestItemID}] is not an ingestible item");
        }
        if (r.reputation != null && !string.IsNullOrEmpty(r.reputation.classID) && r.reputation.amount != 0f)
        {
            var applied = ReputationUtility.Mod(c, r.reputation.classID, r.reputation.amount, ReputationUtility.ResolveWorldID(jobOwner), r.reputation.args);
            if (tooltips != null && applied != 0f)
            {
                var cls = ReputationUtility.GetClass(r.reputation.classID);
                var title = cls == null || string.IsNullOrEmpty(cls.titleKey) ? r.reputation.classID : LocalizeDictionary.QueryThenParse(cls.titleKey);
                tooltips.Add($"{c.CallName} {title} {applied:+0.#;-0.#}");
            }
        }
        if (r.modifyStatusValue != null && r.modifyStatusValue.isValid)
        {
            r.modifyStatusValue.Execute(c, log);
        }
        if (r.trainBaseStat != null && r.trainBaseStat.isValid)
        {
            var applied = c.Stats.TrainBaseStat(r.trainBaseStat.statID, r.trainBaseStat.value, r.trainBaseStat.modKey);
            if (log != null && System.Math.Abs(applied) >= 1e-6f)
                log.AddStats(c.RefID, "stats_base_" + r.trainBaseStat.statID, applied);
        }
        if (r.addTrace != null && r.addTrace.isValid && c.Body != null)
        {
            var def = TraceUtility.GetDefinition(r.addTrace.traceID);
            if (def != null && (r.addTrace.chance >= 1f || Random.value < r.addTrace.chance))
            {
                var candidates = new List<TraceSpot>();
                bool filterSlots = r.addTrace.slots != null && r.addTrace.slots.Count > 0;
                foreach (var part in c.Body.Body)
                {
                    if (part == null || !part.AllowTraces) continue;
                    foreach (var slot in part.TraceSlots)
                    {
                        if (!filterSlots || r.addTrace.slots.Contains(slot))
                            candidates.Add(new TraceSpot(part, slot));
                    }
                }
                if (candidates.Count > 0)
                {
                    var spot = Utility.GetRandomElement(candidates);
                    float amount = r.addTrace.amount > 0f ? r.addTrace.amount : def.defaultAmount;
                    TraceUtility.Add(spot.holder, def, amount, null, spot.slot);
                }
            }
        }

        if (r.toggleTeamStatus)
        {
            if (scr_System_CampaignManager.current.isPlayerPartyMember(c.RefID))
            {
                scr_System_CampaignManager.current.party.RemoveFromParty(c.RefID);
            }
            else
            {
                scr_System_CampaignManager.current.party.AddToParty(c.RefID);
            }
        }

        if (tooltips != null) tooltips.Add($"{c.CallName} {r.Print}");

        if (r.behaviorCooldown > 0 && r.behaviorCooldownID != "")
        {
            c.Relationships.BehaviorCooldown(r.behaviorCooldownID, (int)Utility.RandVariation(r.behaviorCooldown, r.behaviorCooldownVariation),0);
        }
    }
}