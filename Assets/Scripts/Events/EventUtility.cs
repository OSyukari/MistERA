using System.Collections.Generic;
using UnityEngine;
using System;
using System.Linq;

/// <summary>
/// A visible line's text, tooltip and portrait targets, resolved right after the entry's own Results ran. Its log
/// callback only runs once the event next waits, and entries in between may reassign the same target / append keys.
/// </summary>
public class EventLineSnapshot
{
    public string content = "";
    public string tooltip = "";
    /// <summary>copy of Targets[UISpec.PortraitRefKey]; null when the key was missing</summary>
    public List<Character_Trainable> portraitTargets;

    public static EventLineSnapshot Take(EventInstance owner, string rawLine, string rawTooltip, UISpec spec)
    {
        var snap = Take(owner, rawLine, rawTooltip, spec.PortraitRefKey);
        if (!string.IsNullOrEmpty(spec.PortraitFromAP))
        {
            var actor = spec.PortraitRefKey == "self" ? owner.Self :
                snap.portraitTargets?.Count == 1 ? snap.portraitTargets[0] : null;
            owner.ApplyAPPortrait(spec, actor);
        }
        return snap;
    }

    public static EventLineSnapshot Take(EventInstance owner, string rawLine, string rawTooltip, string portraitRefKey)
    {
        var snap = new EventLineSnapshot();
        snap.content = UtilityEX.ParseEventEntry(owner, rawLine);
        snap.tooltip = string.IsNullOrEmpty(rawTooltip) ? "" : UtilityEX.ParseEventEntry(owner, rawTooltip);
        if (portraitRefKey != null && owner.Targets.TryGetValue(portraitRefKey, out var targets) && targets != null)
            snap.portraitTargets = new List<Character_Trainable>(targets);
        if (!string.IsNullOrEmpty(portraitRefKey))
        {
            var subject = portraitRefKey == "self" ? owner.Self
                : snap.portraitTargets != null && snap.portraitTargets.Count > 0 ? snap.portraitTargets[0] : null;
            if (subject != null) owner.CurrentNarrativeSubject = subject;
        }
        return snap;
    }
}

public static class EventUtility
{
    // Role scopes identify a single participant. Never pick an arbitrary actor when two slots share the tag.
    internal static Character_Trainable FindCampaignRole(List<string> arguments)
    {
        if (arguments == null || arguments.Count == 0 || string.IsNullOrEmpty(arguments[0])) return null;
        Character_Trainable match = null;
        foreach (var actor in scr_System_CampaignManager.current.AllCharacters)
        {
            if (!CampaignRoles.Has(actor, arguments[0])) continue;
            if (match != null) return null;
            match = actor;
        }
        return match;
    }

    static readonly string[] SexualRelationshipTypeIDs = new[]
    {
        "relationship_couple", "relationship_marriage", "relationship_fwb", "relationship_slave"
    };

    static readonly string[] AuthorityOverRelationshipTypeIDs = new[]
    {
        "relationship_parent:A",
        "relationship_stepparent:A",
        "relationship_family_guardian:A",
        "relationship_slave:A",
        "relationship_servant:A",
        "relationship_subordinate:A",
        "relationship_prisoner:A",
        "relationship_mentor:A",
        "relationship_ba_teacher_student:A",
        "relationship_erav_filmstudio_director_actor:A",
        "relationship_bully:A"
    };

    static readonly string[] CompromisingRecordTokens = new[]
    {
        "sex", "nsfw", "touch", "undress", "shower", "naked",
        "com_sex_", "com_touch_", "com_furniture_takeShower", "com_furniture_changeOutfit"
    };

    static bool IsCompromisingRecordToken(string value)
    {
        if (string.IsNullOrEmpty(value)) return false;
        for (int i = 0; i < CompromisingRecordTokens.Length; i++)
        {
            if (value.IndexOf(CompromisingRecordTokens[i], StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }
        return false;
    }

    static bool RecordingFeaturesTarget(KojoRecording rec, Character_Trainable target)
    {
        if (rec == null || target == null || rec.ActorSettings == null) return false;
        for (int i = 0; i < rec.ActorSettings.Count; i++)
        {
            var actor = rec.ActorSettings[i];
            if (actor == null) continue;
            if ((!string.IsNullOrEmpty(target.BaseID) && actor.baseID == target.BaseID)
                || (actor.refID != -1 && actor.refID == target.RefID))
                return true;
        }
        return false;
    }

    static bool RecordingHasCompromisingContent(KojoRecording rec)
    {
        if (rec == null || rec.collect == null) return false;
        var coms = scr_System_Serializer.current?.MasterList?.COMs;
        foreach (var kvp in rec.collect)
        {
            var mc = kvp.Value;
            if (mc == null || mc.apRecords == null) continue;
            for (int i = 0; i < mc.apRecords.Count; i++)
            {
                var ap = mc.apRecords[i];
                if (ap == null) continue;
                if (IsCompromisingRecordToken(ap.targetCOMID)) return true;
                if (ap.extraCOMTags != null)
                {
                    for (int t = 0; t < ap.extraCOMTags.Count; t++)
                        if (IsCompromisingRecordToken(ap.extraCOMTags[t])) return true;
                }
                if (coms != null && !string.IsNullOrEmpty(ap.targetCOMID))
                {
                    var comDef = coms.GetByID(ap.targetCOMID);
                    if (comDef?.comTags != null)
                    {
                        for (int t = 0; t < comDef.comTags.Count; t++)
                            if (IsCompromisingRecordToken(comDef.comTags[t])) return true;
                    }
                }
            }
        }
        return false;
    }

    static bool InventoryHasCompromisingRecording(Inventory inv, Character_Trainable target)
    {
        if (inv == null || inv.Contents == null || target == null) return false;
        for (int i = 0; i < inv.Contents.Count; i++)
        {
            var item = inv.Contents[i];
            if (item == null || item.markForDelete || item.Count < 1) continue;
            var recComp = item.Comp_Records;
            if (recComp == null || recComp.Records == null) continue;
            if (RecordingFeaturesTarget(recComp.Records, target) && RecordingHasCompromisingContent(recComp.Records))
                return true;
        }
        return false;
    }

    internal static bool HasCompromisingRecordingOf(Character_Trainable holder, Character_Trainable target)
    {
        if (holder == null || target == null) return false;
        var homeInv = holder.FactionManager?.Faction_Home?.Inventory;
        var partyInv = holder.FactionManager?.CurrentActiveParty?.Inventory;
        var selfInv = holder.Inventory;

        if (InventoryHasCompromisingRecording(homeInv, target)) return true;
        if (partyInv != null && !ReferenceEquals(partyInv, homeInv) && InventoryHasCompromisingRecording(partyInv, target)) return true;
        if (selfInv != null && !ReferenceEquals(selfInv, homeInv) && !ReferenceEquals(selfInv, partyInv) && InventoryHasCompromisingRecording(selfInv, target)) return true;
        return false;
    }

    static bool HasWeaponEquippedOrCarried(Character_Trainable actor)
    {
        if (actor == null) return false;
        if (actor.Inventory?.Contents != null)
        {
            for (int i = 0; i < actor.Inventory.Contents.Count; i++)
            {
                var item = actor.Inventory.Contents[i];
                if (item != null && !item.markForDelete && item.Count > 0 && item.Comp_Weapon != null)
                    return true;
            }
        }
        var equipped = scr_System_CampaignManager.current?.GetAllEquippedItemsFrom(actor);
        if (equipped != null)
        {
            for (int i = 0; i < equipped.Count; i++)
            {
                var item = equipped[i];
                if (item != null && !item.markForDelete && item.Comp_Weapon != null)
                    return true;
            }
        }
        return false;
    }

    static bool HasPhysicalAdvantageOver(Character_Trainable coercer, Character_Trainable target)
    {
        if (coercer == null || target == null) return false;
        if (target.isRestrained) return true;
        if (target.Stats?.Stamina != null && target.Stats.Stamina.ValuePercentile < 0.35f) return true;
        if (target.Stats?.HP != null && target.Stats.HP.ValuePercentile < 0.5f) return true;
        if (HasWeaponEquippedOrCarried(coercer)) return true;

        float coercerStr = coercer.Stats?.Strength != null ? coercer.Stats.Strength.FinalValue() : 0f;
        float targetStr = target.Stats?.Strength != null ? target.Stats.Strength.FinalValue() : 0f;
        if (coercerStr > targetStr) return true;

        int coercerMelee = coercer.GetSkillLevel("skill_melee");
        int targetMelee = target.GetSkillLevel("skill_melee");
        if (coercerMelee > targetMelee) return true;

        return false;
    }
    /// <summary>
    /// This function does not automatically register and start this event in handler
    /// </summary>
    /// <param name="j"></param>
    /// <param name="p"></param>
    /// <param name="startImmediate"></param>
    /// <returns></returns>
    /// <summary>
    /// A saved event package outside expeditions (e.g. ActionPackage.onResolve): self = self, the package's targets,
    /// strings and scope/generation overrides, then loaded - like the expedition overload, without its expedition parts
    /// (keywords, log memories, silent runs). Not registered: the caller starts it. Null when the package is empty.
    /// </summary>
    public static EventInstance StartEvent(Character_Trainable self, SerializableEventPackage p)
    {
        if (p == null || !p.isValid) return null;
        var inst = new EventInstance(self, p.eventID, p.eventLabel, 300, false);
        foreach (var k in p.Targets)
        {
            var crs = new List<Character_Trainable>();
            foreach (var refid in k.Value)
            {
                var c = scr_System_CampaignManager.current.FindInstanceByID(refid);
                if (c != null) crs.Add(c);
            }
            inst.Targets[k.Key] = crs;
        }
        foreach (var k in p.AppendStrings) inst.AppendStrings[k.Key] = new List<string>(k.Value);
        if (p.overrideTargetScope)
        {
            inst.overrideTargetScope = true;
            inst.OverrideTargetScope = p.targetScopes;
        }
        if (p.overrideTargetGen)
        {
            inst.overrideTargetGen = true;
            inst.OverrideTargetGen = p.targetGens;
        }
        inst.LoadNext(p.eventID, p.eventLabel);
        return inst;
    }

    public static EventInstance StartEvent(Job_Expedition j, SerializableEventPackage p, ExpeditionSilentRunner.Sink silentSink = null,
        Action<I_Records> experienceObserver = null, Func<bool, ExpeditionMessageEntry> logEntry = null)
    {
        EventInstance inst = new EventInstance(scr_System_CampaignManager.current.Player, p.eventID, p.eventLabel, 300, false);
        inst.ExperienceObserver = experienceObserver;
        if (j != null && logEntry != null)
            inst.LogMemoryResolver = (actor, create) => j.ResolveLogMemory(logEntry(create), actor, create);
        // silent (ExpeditionSilentRunner): set before LoadNext, whose validation may already end the instance
        if (silentSink != null)
        {
            inst.silent = true;
            inst.SilentSink = silentSink;
            inst.SilentFamily = new ExpeditionSilentRunner.ExecutionFamily();
        }
        inst.TrackExperience(inst.message.exp);
        foreach(var k in p.Targets)
        {
            List<Character_Trainable> crs = new List<Character_Trainable>();
            foreach (var refid in k.Value) crs.Add(scr_System_CampaignManager.current.FindInstanceByID(refid));
            inst.Targets.Add(k.Key, crs);
        }
        foreach(var k in p.AppendStrings)
        {
            inst.AppendStrings.Add(k.Key, new List<string>(k.Value));
        }
        if (p.PartyMemberSnapshots != null)
            foreach (var snapshot in p.PartyMemberSnapshots)
                inst.PartyMemberSnapshots[snapshot.Key] = snapshot.Value.Select(member => new PartyMemberSnapshot
                {
                    charaRef = member.charaRef, memberTypeID = member.memberTypeID
                }).ToList();
        // New packages retain the encounter's snapshot; old saves fall back to the owning expedition.
        if (!inst.AppendStrings.ContainsKey(ExpeditionUtility.FeatureKeywordsKey))
        {
            var expedition = p.rescueJobID < 0 ? j?.Expedition
                : (scr_System_CampaignManager.current.FindJobInstanceByID(p.rescueJobID) as Job_Expedition)?.Expedition;
            ExpeditionUtility.InjectFeatureKeywords(inst.AppendStrings, expedition);
        }
        if ( p.overrideTargetScope)
        {
            inst.overrideTargetScope = true;
            inst.OverrideTargetScope = p.targetScopes;
        }
        if (p.overrideTargetGen)
        {
            inst.overrideTargetGen = true;
            inst.OverrideTargetGen = p.targetGens;
        }
        inst.LoadNext(p.eventID, p.eventLabel);
        return inst;
        //scr_UpdateHandler.current.EventHandler.StartEvent(inst, startImmediate);
       // return inst;
    }

    /// <summary>
    /// Personality override of a player-picked dialogue event (tab_dialogue.Button_DialogueEvent): the talked-to
    /// character's personality may list events to play instead of defaultInstance's event
    /// (Character_Personality.GetDialogueEventOverrides, fallback personality included). Each is built for the same self
    /// and validated in order; the first valid one is returned. None (or no personality / no list) -> defaultInstance.
    /// Overrides are resolved once - an override event is never overridden itself.
    /// </summary>
    public static EventInstance ResolveDialogueOverride(EventInstance defaultInstance, string defaultEventID, Character_Trainable talkTarget)
    {
        if (defaultInstance == null || talkTarget == null) return defaultInstance;

        if (talkTarget.HasQuestOverride(QuestOverrideType.DialogueEvent))
        {
            var questOverrideIDs = new List<string>();
            talkTarget.CollectQuestDialogueEventOverrides(defaultEventID, questOverrideIDs);
            for (int i = 0; i < questOverrideIDs.Count; i++)
            {
                var candidate = new EventInstance(defaultInstance.Self, questOverrideIDs[i], "", forbidGeneration: true);
                if (candidate.isValid) return candidate;
            }
        }

        var personality = talkTarget.Relationships?.Personality;
        if (personality == null) return defaultInstance;
        foreach (var overrideID in personality.GetDialogueEventOverrides(defaultEventID))
        {
            if (string.IsNullOrEmpty(overrideID)) continue;
            var candidate = new EventInstance(defaultInstance.Self, overrideID, "", forbidGeneration: true);
            if (candidate.isValid) return candidate;
        }
        return defaultInstance;
    }


    /// <summary>Any null (or destroyed - Unity ==) character in list; null list = false.</summary>
    static bool HasNullChara(List<Character_Trainable> list)
    {
        if (list == null) return false;
        for (int i = 0; i < list.Count; i++)
            if (list[i] == null) return true;
        return false;
    }

    /// <summary>Index of the first character in list with this RefID, -1 if none.</summary>
    static int IndexOfRefID(List<Character_Trainable> list, int refID)
    {
        for (int i = 0; i < list.Count; i++)
            if (list[i] != null && list[i].RefID == refID) return i;
        return -1;
    }

    /// <summary>Adds c under key, then drops duplicates in place (first occurrence kept, like Distinct).</summary>
    static void AddTargetDistinct(Dictionary<string, List<Character_Trainable>> targets, string key, Character_Trainable c)
    {
        if (!targets.TryGetValue(key, out var list))
        {
            list = new List<Character_Trainable>();
            targets.Add(key, list);
        }
        list.Add(c);
        Utility.DistinctInPlace(list);
    }

    public static bool Validate(Event ev, EventInstance instance)
    {
        instance.PrepareTargetValidation(ev);
        if (!isCharaValid(ev.SelfValidator, instance, instance.Self)) return false;

        var targetGens = instance.overrideTargetGen && instance.UsesTargetOverrides(ev) ? instance.OverrideTargetGen : ev.TargetGeneration;
        if (targetGens.Count > 0 && !instance.generated)
        {
            if (instance.forbidGeneration) return false;

            instance.generated = true;
            instance.RelevantActors = null;

            foreach(var generationParameters in targetGens)
            {
                //Debug.Log($"targetGens start, allowScope? {generationParameters.allowScope} refkeycount? {generationParameters.scopeReplacer.refKeys.Count} baseScope? {generationParameters.scopeReplacer.baseScope}");
                if (generationParameters.allowScope )
                {
                    if (generationParameters.scopeReplacer.maxTargetCount == -1 || generationParameters.scopeReplacer.maxTargetCount > 5)
                    {
                        Debug.LogError($"{instance.Name} generationParameters scopeReplacer has dangerous maxTargetCount [{generationParameters.scopeReplacer.maxTargetCount}], defaulting it to 2");
                        generationParameters.scopeReplacer.maxTargetCount = 2;
                    }
                    if (FindTargets(generationParameters.scopeReplacer, instance, instance.Self, ref instance.Targets))
                    {
                        Debug.Log($"{instance.Name} reuse chara SUCCESS !! {instance.Targets[generationParameters.scopeReplacer.refKeys[0]].Count} actors reused");
                        continue;
                    }
                    else
                    {
                        Debug.Log($"{instance.Name} reuse chara fail, generating !!");
                    }
                }
                
                Manageable_Party party = null;
                var baseFaction = generationParameters.factionTemplate == "" ? null : scr_System_CampaignManager.current.FindFactionByID(generationParameters.factionTemplate);

                if (baseFaction != null)
                {
                    var key = generationParameters.mergeFactionKey;
                    if (key != "" && instance.Targets.ContainsKey(key))
                    {
                        var faction = UtilityEX.GetActiveFactionFrom(instance.Targets[key]);
                        if (faction != null && faction is Manageable_Party && (faction as Manageable_Party).FactionOwnerRoot.ID == baseFaction.ID)
                        {
                            party = (Manageable_Party) faction;
                        }
                    }

                    if (party == null) party = baseFaction.CreateParty();
                }

                if (party != null)
                {
                    foreach(var g in generationParameters.encounterTemplates)
                    {
                        if (g.isValid)
                        {
                            var encounter = scr_System_Serializer.current.MasterList.Encounters.GetByID(g.GetRandEntry);
                            if (encounter != null)
                            {
                                foreach (var i in encounter.frontline)
                                {
                                    var c = GenerateTargets(i);
                                    if (c != null)
                                    {
                                        c.FactionManager.AddToParty(party, scr_System_Serializer.current.MasterList.MapPlans.GetByID_MemberType(g.status), true);

                                        foreach (var key in g.frontlineKeys) AddTargetDistinct(instance.Targets, key, c);

                                        c.isTemporaryActor = true;
                                    }
                                }
                                foreach (var i in encounter.support)
                                {
                                    var c = GenerateTargets(i);
                                    if (c != null)
                                    {
                                        c.FactionManager.AddToParty(party, scr_System_Serializer.current.MasterList.MapPlans.GetByID_MemberType(g.status), true);

                                        foreach (var key in g.supportKeys) AddTargetDistinct(instance.Targets, key, c);

                                        c.isTemporaryActor = true;
                                    }

                                }

                                foreach (var item in encounter.inventory)
                                {
                                    party.Inventory.AddItem(WorldManager.Instantiate(item));
                                }
                            }
                        }
                    }
                }
                else
                {
                    Debug.LogError("null party");
                }

                foreach (var i in generationParameters.charaTemplate)
                {
                    var c = GenerateTargets(i.baseID);
                    if (c != null)
                    {
                        if (party != null)
                        {
                            c.FactionManager.AddToParty(party, scr_System_Serializer.current.MasterList.MapPlans.GetByID_MemberType(i.status), true);
                        }

                        foreach (var key in i.refKeys) AddTargetDistinct(instance.Targets, key, c);

                        c.isTemporaryActor = true;
                    }
                }

                if (party != null)
                {
                    foreach(var entry in generationParameters.factionInventory)
                    {
                        party.Inventory.AddItem(WorldManager.Instantiate(entry));
                    }
                }else if (generationParameters.factionInventory.Count > 0)
                {
                    Debug.Log($"Event NPC Generation error: failed to create party for [{generationParameters.factionTemplate}], this will cause error down the line");
                }
            }
        }

        if (!instance.scoped)
        {
            var targetScopes = instance.overrideTargetScope && instance.UsesTargetOverrides(ev) ? instance.OverrideTargetScope : ev.TargetValidators;
            foreach (var targetscope in targetScopes)
            {
                if (!FindTargets(targetscope, instance, instance.Self, ref instance.Targets))
                {

                    return false;
                }
                else
                {
                    // List<string> names = new List<string>();

                    // foreach (var i in instance.Targets[targetscope.refKey]) names.Add(i.FirstName);
#if UNITY_EDITOR
                    // if (scr_System_CentralControl.current.LogPrefs.DLog_Events) Debug.Log($"TargetScope {targetscope.baseScope} find targets {instance.Targets[targetscope.refKey].Count} {String.Join("|", names)}");
#endif
                }
            }
            instance.scoped = true;
        }

        return true;
    }

    /// <summary>
    /// Read-only explanation of why ev cannot be built for self (OnDialogue_Permissions buttons): runs the same checks as
    /// Validate on a throwaway instance, but every condition separately, adding one localized line per failure to reasons.
    /// Never generates targets (generation is reported instead) and never registers cooldowns. Conditions that are random
    /// by nature (randomChance, rollLaborBirth) still roll - do not use them on menu events. True when nothing failed.
    /// Start limits (cooldown / already running) are EventManager.CanStart's job.
    /// </summary>
    public static bool Diagnose(Event ev, Character_Trainable self, List<string> reasons)
    {
        int before = reasons.Count;
        if (ev == null)
        {
            reasons.Add(LocalizeDictionary.QueryThenParse("ui_eventDiag_invalidEvent"));
            return false;
        }
        if (ev.events == null || ev.events.Count == 0) reasons.Add(LocalizeDictionary.QueryThenParse("ui_eventDiag_invalidEvent"));

        var inst = new EventInstance(self, ev.ID, "", immediateInit: false, forbidGeneration: true);
        inst.PrepareTargetValidation(ev);

        foreach (var cond in ev.SelfValidator.chara_conditions)
            if (!isValid(cond, inst, self)) reasons.Add(DescribeFailedCondition(cond, inst, self));
        foreach (var cond in ev.SelfValidator.room_conditions)
            if (!isValid(cond, self)) reasons.Add(LocalizeDictionary.QueryThenParse("ui_eventDiag_roomCondition")
                .Replace("$condition$", String.Join(" ", cond.parameters)));

        if (ev.TargetGeneration.Count > 0) reasons.Add(LocalizeDictionary.QueryThenParse("ui_eventDiag_generation"));

        foreach (var scope in ev.TargetValidators)
        {
            int scopeBefore = reasons.Count;
            if (scope.baseScope == TargetScope.CurrentTarget)
            {
                var target = RemoteCommunicationUtility.ActiveRemoteTarget ?? scr_System_CampaignManager.current.CurrentTarget;
                if (target == null) reasons.Add(LocalizeDictionary.QueryThenParse("ui_eventDiag_noCurrentTarget"));
                else
                {
                    foreach (var cond in scope.chara_conditions)
                        if (!isValid(cond, inst, target)) reasons.Add(DescribeFailedCondition(cond, inst, target));
                }
            }
            // also binds the scope's keys, so later scopes' conditions see them as Validate would
            if (!FindTargets(scope, inst, self, ref inst.Targets) && reasons.Count == scopeBefore)
                reasons.Add(LocalizeDictionary.QueryThenParse("ui_eventDiag_noTarget").Replace("$keys$", String.Join(", ", scope.refKeys)));
        }

        return reasons.Count == before;
    }

    /// <summary>One line for a failed chara condition: its invalidTooltip, else a permission-specific or generic description.</summary>
    static string DescribeFailedCondition(Event_CharaCondition cond, EventInstance ev, Character_Trainable c)
    {
        string name = c == null ? "-" : c.CallName;
        if (!string.IsNullOrEmpty(cond.invalidTooltip))
            return LocalizeDictionary.QueryThenParse(cond.invalidTooltip).Replace("$name$", name);

        if (c != null && cond.parameters.Count > 0 && IsPermissionCondition(cond.parameters[0]))
        {
            var permissionReason = DescribeFailedPermissionCondition(cond, ev, c);
            if (permissionReason != "") return permissionReason;
        }

        var parts = new List<string>();
        if (cond.parameters.Count > 0) parts.Add(String.Join(" ", cond.parameters));
        if (cond.charaReq != null) parts.Add("charaReq");
        if (cond.requireTraits != null && cond.requireTraits.Count > 0) parts.Add("requireTraits");
        if (cond.excludeTraits != null && cond.excludeTraits.Count > 0) parts.Add("excludeTraits");
        if (cond.requireSymptomaticPMS) parts.Add("requireSymptomaticPMS");
        if (cond.selfRelationshipRequirement != null) parts.Add("selfRelationshipRequirement");
        if (cond.requireKojoVariable != null) parts.Add($"requireKojoVariable {cond.requireKojoVariable.variableID}");
        if (cond.requireFactionDebt != null) parts.Add("requireFactionDebt");
        return LocalizeDictionary.QueryThenParse("ui_eventDiag_condition")
            .Replace("$name$", name).Replace("$condition$", parts.Count > 0 ? String.Join(", ", parts) : "?");
    }

    static bool IsPermissionCondition(string parameter)
    {
        return parameter == "hasPermission" || parameter == "hasPermissionGrant" || parameter == "meetsPermissionRequirements"
            || parameter == "acceptsPermissionRequest" || parameter == "canRequestPermission";
    }

    static bool TestPermissionCondition(string parameter, PermissionQueryResult q, DateTime now, Character_Trainable granter, Character_Trainable holder)
    {
        switch (parameter)
        {
            case "hasPermission": return q.HasPermission;
            case "hasPermissionGrant": return q.Grants.Any(g => g.IsWithinLifetime(now));
            case "meetsPermissionRequirements": return q.MeetsRelationshipRequirements;
            case "acceptsPermissionRequest": return AcceptsPermissionRequest(q, granter, holder);
            case "canRequestPermission": return PermissionService.CanRequest(granter, holder, q);
            default: return false;
        }
    }

    /// <summary>The same eligibility and deterministic decision as an automatic in-act request.</summary>
    static bool AcceptsPermissionRequest(PermissionQueryResult q, Character_Trainable granter, Character_Trainable holder)
    {
        return PermissionService.AcceptsRequest(granter, holder, q);
    }

    /// <summary>
    /// Resolves a permission condition [name, permissionID, holderKey, optional bool]: granter = the checked character,
    /// holders = holderKey via TryResolveExecTargets. False on bad arguments, no holder, or any invalid pair (self-pair,
    /// unknown permission) - so an expected "false" never passes on a broken pair.
    /// </summary>
    static bool TryQueryPermissionCondition(Event_CharaCondition r, EventInstance ev, Character_Trainable granter,
        out List<Character_Trainable> holders, out List<PermissionQueryResult> results, out bool expected)
    {
        results = null;
        holders = null;
        expected = r.parameters.Count < 4 || !bool.TryParse(r.parameters[3], out var exp) || exp;
        if (r.parameters.Count < 3 || granter == null || ev == null) return false;
        if (!TryResolveExecTargets(ev, r.parameters[2], out holders) || holders == null || holders.Count == 0) return false;
        results = new List<PermissionQueryResult>();
        foreach (var holder in holders)
        {
            var q = PermissionService.Query(granter, holder, r.parameters[1]);
            if (q.Error.Length != 0) return false;
            results.Add(q);
        }
        return true;
    }

    static bool CheckPermissionCondition(Event_CharaCondition r, EventInstance ev, Character_Trainable granter)
    {
        if (!TryQueryPermissionCondition(r, ev, granter, out var holders, out var results, out var expected)) return false;
        var now = scr_System_Time.current != null ? scr_System_Time.current.getCurrentTime() : default(DateTime);
        for (int i = 0; i < results.Count; i++)
            if (TestPermissionCondition(r.parameters[0], results[i], now, granter, holders[i]) != expected) return false;
        return true;
    }

    /// <summary>Per failing holder: what the permission condition expected, with missing relationship tags or current sources.</summary>
    static string DescribeFailedPermissionCondition(Event_CharaCondition cond, EventInstance ev, Character_Trainable granter)
    {
        if (!TryQueryPermissionCondition(cond, ev, granter, out var holders, out var results, out var expected)) return "";
        var now = scr_System_Time.current != null ? scr_System_Time.current.getCurrentTime() : default(DateTime);
        var parameter = cond.parameters[0];
        var lines = new List<string>();
        for (int i = 0; i < results.Count; i++)
        {
            var q = results[i];
            if (TestPermissionCondition(parameter, q, now, granter, holders[i]) == expected) continue;

            string key;
            string requirements = "";
            if (parameter == "hasPermission") key = expected
                ? (q.MissingRelationshipTags.Count > 0 ? "ui_eventDiag_permissionMissing_tags" : "ui_eventDiag_permissionMissing")
                : "ui_eventDiag_permissionPresent";
            else if (parameter == "hasPermissionGrant") key = expected ? "ui_eventDiag_permissionNoGrant" : "ui_eventDiag_permissionHasGrant";
            else if (parameter == "acceptsPermissionRequest" || parameter == "canRequestPermission")
            {
                // the first unmet part: not requestable, the relationship tags, then the request requirements
                if (!expected) key = "ui_eventDiag_permissionWouldAccept";
                else if (!q.Definition.requestable) key = "ui_eventDiag_permissionNotRequestable";
                else if (!q.MeetsRelationshipRequirements) key = "ui_eventDiag_permissionMissingTags";
                else
                {
                    key = "ui_eventDiag_permissionRequestUnmet";
                    requirements = PermissionService.RequestTooltip(granter, holders[i], q);
                }
            }
            else key = expected ? "ui_eventDiag_permissionMissingTags" : "ui_eventDiag_permissionMeetsTags";

            lines.Add(LocalizeDictionary.QueryThenParse(key)
                .Replace("$granter$", granter.CallName)
                .Replace("$holder$", holders[i] == null ? "-" : holders[i].CallName)
                .Replace("$permission$", LocalizeDictionary.QueryThenParse(q.Definition.displayName))
                .Replace("$tags$", DescribeRelationshipTags(q.MissingRelationshipTags))
                .Replace("$sources$", DescribePermissionSources(q))
                .Replace("$requirements$", requirements));
        }
        return String.Join("\n", lines);
    }

    /// <summary>Localized "relationshipTag_[tag]" names, falling back to the raw tag.</summary>
    public static string DescribeRelationshipTags(IReadOnlyList<string> tags)
    {
        return String.Join(", ", tags.Select(t => LocalizeDictionary.QueryThenParse("relationshipTag_" + t, t)));
    }

    /// <summary>Localized "ui_permissionSource_[flag]" per effective source, with the providing relationships' names.</summary>
    public static string DescribePermissionSources(PermissionQueryResult q)
    {
        var parts = new List<string>();
        foreach (PermissionEffectiveSource flag in Enum.GetValues(typeof(PermissionEffectiveSource)))
        {
            if (flag == PermissionEffectiveSource.None || (q.Sources & flag) == 0) continue;
            var label = LocalizeDictionary.QueryThenParse("ui_permissionSource_" + flag);
            var relationships = q.Relationships.Where(x => x.kind == flag).Select(x => x.relationship.DisplayName).Distinct().ToList();
            if (relationships.Count > 0) label += $" ({String.Join(", ", relationships)})";
            parts.Add(label);
        }
        return String.Join(", ", parts);
    }

    public static bool isCharaValid(Event.EventScope_Self self, EventInstance ev, Character_Trainable c)
    {
        foreach (var cond in self.chara_conditions) if (!isValid(cond, ev, c)) return false;
        foreach (var cond in self.room_conditions) if (!isValid(cond, c)) return false;
        return true;
    }

    static bool IsRoomQuietOneOnOne(Room_Instance room)
    {
        if (room == null) return false;
        var occupants = room.RoomChara;
        int awakeNoticing = 0;
        for (int i = 0; i < occupants.Count; i++)
        {
            var occ = occupants[i];
            if (occ == null || occ.isTimeStopped) continue;
            if (room.OccupantCanNotice(i))
            {
                awakeNoticing++;
                if (awakeNoticing > 2) return false;
            }
        }
        return true;
    }

    public static bool isValid(Event.RoomCondition r, Character_Trainable c)
    {
        bool hasBoolChecks = r.isPlayerPrivateRoom || r.isSelfRoomOwner || r.notSelfRoomOwner || r.isQuietOneOnOne;
        if (!hasBoolChecks && r.parameters.Count < 1) return true;
        else if (c == null) return false;

        var room = scr_System_CampaignManager.current.Map.FindRoomByChara(c.RefID);
        if (room == null) return false;

        if (hasBoolChecks)
        {
            var faction = room.FactionOwner as Manageable;
            if (r.isPlayerPrivateRoom && (!room.isRoomPrivate || faction == null || !faction.IsRoomOwner(room.RefID, 0)))
                return false;
            if (r.isSelfRoomOwner && (faction == null || !faction.IsRoomOwner(room.RefID, c.RefID)))
                return false;
            if (r.notSelfRoomOwner && faction != null && faction.IsRoomOwner(room.RefID, c.RefID))
                return false;
            if (r.isQuietOneOnOne && !IsRoomQuietOneOnOne(room))
                return false;
        }

        if (r.parameters.Count < 1) return true;

        switch (r.parameters[0])
        {
            case "isRoomPrivate":
                return room.isRoomPrivate;
            case "hasExit":
                return room.FactionOwner != null && room.FactionOwner.MainExit != null && scr_System_CampaignManager.current.Map.Findpath(c.RefID, room.FactionOwner.MainExit.RefID, room.RefID) != null;
            default:
                return true;
        }
    }

    public static Character_Trainable GenerateTargets(string r)
    {
        return scr_System_CampaignManager.current.InstantiateCharacter_FromBaseID(r, scr_System_CampaignManager.current.TemporaryRoom);
    }

    /// <summary>
    /// Exist check will be performed before this function is called. If a refkey is called and either doesnt exist or no entry, then will return false
    /// </summary>
    /// <param name="r"></param>
    /// <param name="ev"></param>
    /// <param name="c"></param>
    /// <returns></returns>
    public static bool isValid(Event_CharaCondition r, EventInstance ev, Character_Trainable c)
    {
        if (r.selfRelationshipRequirement != null)
        {
            if (ev?.Self == null || c == null) return false;
            var relationship = ev.Self.Relationships.PeekRelationshipWith(c);
            if (relationship == null || !r.selfRelationshipRequirement.Validate(relationship)) return false;
        }

        if (r.requireFactionDebt != null && r.requireFactionDebt.isValid)
        {
            if (r.requireFactionDebt.appendStringKey != "")
            {
                var value = r.requireFactionDebt.CurrentAmount;
                if (!ev.AppendStrings.ContainsKey(r.requireFactionDebt.appendStringKey)) ev.AppendStrings.Add(r.requireFactionDebt.appendStringKey, new List<string>());
                ev.AppendStrings[r.requireFactionDebt.appendStringKey].Add(value.ToString());
            }

            return r.requireFactionDebt.Validate();
        }

        if (r.requireKojoVariable != null && r.requireKojoVariable.isValid)
        {
            if (c == null) return false;
            Character_Trainable relationTarget = ev.Self;
            if (r.relationshipTargetKey != "" && r.relationshipTargetKey != "self")
            {
                if (!ev.Targets.TryGetValue(r.relationshipTargetKey, out var targets) || targets.Count < 1) return false;
                relationTarget = targets[0];
            }
            var rel = c.Relationships.FindRelationshipWith(relationTarget);
            if (rel == null) return false;

            if (r.requireKojoVariable.appendStringKey != "")
            {
                var value = c.Relationships.GetKojoVariable(r.requireKojoVariable.isDailyVariable, rel, r.requireKojoVariable.variableID);
                if (!ev.AppendStrings.ContainsKey(r.requireKojoVariable.appendStringKey)) ev.AppendStrings.Add(r.requireKojoVariable.appendStringKey, new List<string>());
                ev.AppendStrings[r.requireKojoVariable.appendStringKey].Add(value.ToString());
            }

            return r.requireKojoVariable.Validate(rel);
        }

        if (r.charaReq != null)
        {
            if (c == null) return false;
            List<string> reqTooltip = null;   // no tooltip text needed
            if (!CharaReqUtility.Validate(r.charaReq, ref reqTooltip, c, out var reqHardlock)) return false;
        }

        if (r.requireTraits != null && r.requireTraits.Count > 0)
        {
            if (c?.Stats == null) return false;
            bool matched = false;
            for (int i = 0; i < r.requireTraits.Count; i++)
            {
                if (c.Stats.HasTrait(r.requireTraits[i])) { matched = true; break; }
            }
            if (!matched) return false;
        }

        if (r.excludeTraits != null && r.excludeTraits.Count > 0)
        {
            if (c == null) return false;
            if (c.Stats != null)
            {
                for (int i = 0; i < r.excludeTraits.Count; i++)
                {
                    if (c.Stats.HasTrait(r.excludeTraits[i])) return false;
                }
            }
        }

        if (r.requireSymptomaticPMS)
        {
            if (c?.Stats == null || !c.Stats.HasSymptomaticPMS()) return false;
        }

        if (r.parameters.Count < 1) return true;
        else if (r.parameters[0] == "isSilent")
            return ev != null && (r.parameters.Count < 2 ? ev.silent
                : bool.TryParse(r.parameters[1], out var expectedSilent) && ev.silent == expectedSilent);
        else if (c == null) return false;

        if (r.parameters[0] == "isInTargets")
            return r.parameters.Count == 2 && ev != null
                && ev.Targets.TryGetValue(r.parameters[1], out var membershipTargets) && membershipTargets.Contains(c);

        if (r.parameters[0] == "hasRelationshipWith")
        {
            // Checked character -> one distinct target; never create a relationship while probing.
            if (r.parameters.Count < 3 || !TryResolveExecTargets(ev, r.parameters[1], out var relationshipTargets)
                || relationshipTargets == null || relationshipTargets.Count != 1 || relationshipTargets[0] == null
                || relationshipTargets[0] == c) return false;
            return c.Relationships?.PeekRelationshipWith(relationshipTargets[0])
                ?.HasRelationshipType(r.parameters.Skip(2).ToList()) == true;
        }

        var room = scr_System_CampaignManager.current.Map.FindRoomByChara(c.RefID);

        var debug = scr_System_CentralControl.current.LogPrefs.DLog_Events;

        if (r.requireKojoVariable != null)
        {
            // TODO
        }

        switch (r.parameters[0])
        {
            case "exists":
                //if (debug) Debug.Log($"exist {(c != null ? c.FirstName : "null")}");
                return c != null;
            case "excludePlayer":
                //if (debug) Debug.Log($"excludePlayer {c.FirstName} {scr_System_CampaignManager.current.Player != c}");
                return scr_System_CampaignManager.current.Player != c;
            case "excludeSelf":
                // excludeSelf -- c is not the event's self (e.g. a faction-members scope that would otherwise include self)
                return ev?.Self != c;
            case "isPlayer":
                //if (debug) Debug.Log($"excludePlayer {c.FirstName} {scr_System_CampaignManager.current.Player == c}");
                return scr_System_CampaignManager.current.Player == c;
            case "isPlayerPartyMember":
            {
                bool expected = r.parameters.Count < 2 || !bool.TryParse(r.parameters[1], out var exp) || exp;
                return scr_System_CampaignManager.current.isPlayerPartyMember(c.RefID) == expected;
            }
            case "hasCampaignRole":
                return r.parameters.Count >= 2 && CampaignRoles.Has(c, r.parameters[1]);
            case "isActorBaseID":
                if (r.parameters.Count < 2) return false;
                else return c.BaseID == r.parameters[1];
            case "hasActionPackageType":
                if (r.parameters.Count < 2) return false;
                else
                {
                    bool arg2 = r.parameters.Count >= 3 && bool.TryParse(r.parameters[2], out bool _a) ? bool.Parse(r.parameters[2]) : true;
                    bool arg3 = r.parameters.Count >= 4 && bool.TryParse(r.parameters[3], out bool _b) ? bool.Parse(r.parameters[3]) : false;
                    var packages = scr_System_CampaignManager.current.GetExistingPackages(c, arg2, arg3, false);
                    //Debug.Log($"found relevant package {packages.Count}");
                    var results = packages.FindAll(x => UtilityEX.MatchAPbyType(x, r.parameters[1]));
                    return results.Count > 0;
                }
            case "isConscious":
                //if (debug) Debug.Log($"isConscious {c.FirstName} {!c.Stats.isConsciousnessUnconscious}");
                return !c.Stats.isConsciousnessUnconscious;
            case "isUnconscious":
                return c.Stats.isConsciousnessUnconscious;
            case "isFemale":
                return c.isFemale;
            case "isMale":
                return c.isMale;
            case "isSleeping":
                return c.Stats.isSleeping;
            case "allowRemoteComm":
                return RemoteCommunicationUtility.CanRemoteCommunicate(c);
            case "canAnswerRemoteComm":
                return RemoteCommunicationUtility.CanAnswerCall(c);
            case "remoteCommState":
            case "greetingState":
                return r.parameters.Count >= 2 && RemoteCommunicationUtility.GetRemoteGreetingState(c) == r.parameters[1];
            case "isRoomOwner":
                if (r.parameters.Count >= 2 && bool.TryParse(r.parameters[1], out bool isRoomOwner))
                {
                    return room != null && room.FactionOwner != null && Utility.CompareValue(room.FactionOwner.RoomOwners(room.RefID).Contains(c.RefID), LogicalOperand.eq, isRoomOwner);
                }
                else return false;
            case "canRequestLeave":
                // [targetKey] - c = requester; true if c may ask anyone in targetKey to leave (RequestLeaveUtility.CanRequestLeave)
                if (r.parameters.Count >= 2 && ev.Targets.TryGetValue(r.parameters[1], out var leaveTargets))
                {
                    foreach (var leaveTarget in leaveTargets)
                    {
                        if (RequestLeaveUtility.CanRequestLeave(c, leaveTarget, out _)) return true;
                    }
                    return false;
                }
                else return false;
            case "canBeRequestedToLeave":
                // [requesterKey] - c = target; requester is self, or the first chara in requesterKey (RequestLeaveUtility.CanRequestLeave)
                {
                    var requester = ev.Self;
                    if (r.parameters.Count >= 2 && r.parameters[1] != "" && r.parameters[1] != "self")
                    {
                        if (!ev.Targets.TryGetValue(r.parameters[1], out var requesters) || requesters.Count < 1) return false;
                        requester = requesters[0];
                    }
                    return RequestLeaveUtility.CanRequestLeave(requester, c, out _);
                }
            case "canJoinPrivacyAction":
                // [ownerKey, optional bool atThreshold] - c = joiner; owner is self, or the first chara in ownerKey
                // (RequestLeaveUtility.TryGetJoinablePrivacyAction). atThreshold: the join's check rate (JoinCheckRate) must also
                // reach DeterministicThreshold, whether deterministic rolls are on (the join then always passes) or not (it may
                // still fail) - an NPC only tries a join that is likely to pass
                {
                    var privacyOwner = ev.Self;
                    if (r.parameters.Count >= 2 && r.parameters[1] != "" && r.parameters[1] != "self")
                    {
                        if (!ev.Targets.TryGetValue(r.parameters[1], out var owners) || owners.Count < 1) return false;
                        privacyOwner = owners[0];
                    }
                    if (!RequestLeaveUtility.TryGetJoinablePrivacyAction(privacyOwner, c, out var joinSource, out var joinCopy)) return false;
                    if (r.parameters.Count >= 3 && bool.TryParse(r.parameters[2], out bool atThreshold) && atThreshold)
                        return JoinCheckRate(joinSource, joinCopy) >= scr_System_CampaignManager.current.DeterministicThreshold;
                    return true;
                }
            case "isOnEventCooldownWithSelf":
                // [eventID, bool] - c = target; a cooldown of eventID registered with ev.Self as self and c among its targets is active (EventManager.hasCooldownWith)
                if (r.parameters.Count >= 3 && bool.TryParse(r.parameters[2], out bool onCooldown))
                {
                    return scr_UpdateHandler.current.EventHandler.hasCooldownWith(r.parameters[1], ev.Self, c) == onCooldown;
                }
                else return false;
            case "isOppositeSexForRoom":
                // [bool] - Room_Instance.IsOppositeSex against c's current room gender preference
                if (r.parameters.Count >= 2 && bool.TryParse(r.parameters[1], out bool isOppositeSex))
                {
                    return room != null && room.IsOppositeSex(c) == isOppositeSex;
                }
                else return false;
            case "canMove":
                if (r.parameters.Count >= 2 && bool.TryParse(r.parameters[1], out bool canMove))
                {
                    return Utility.CompareValue(c.canMove, LogicalOperand.eq, canMove);
                }
                else return false;
            case "isPartyLocked":
                // isPartyLocked [bool] - held in a locked party (kidnapped / MIA), regardless of MemberType or sleep
                if (r.parameters.Count >= 2 && bool.TryParse(r.parameters[1], out bool isPartyLocked))
                {
                    return c.FactionManager.isPartyLocked == isPartyLocked;
                }
                else return false;
            case "hasJoinableAP":
                if (ev.Self == null) return false;
                return c.CurrentJob.GetExistingPackages(c, false, false, false).FindAll(x => x.AllowJoining && (bool)(x.canJoinAP(ev.Self, out var a, out var b, out var ttps) >= 0)).Count > 0;
            case "isWorkingOnJob":
                if (r.parameters.Count >= 2 && bool.TryParse(r.parameters[1], out bool isWorkingOnJob))
                {
                    if (debug) Debug.Log($"isWorkingOnJob {c.FirstName} {c.isWorkingOnJob} eq {isWorkingOnJob}");
                    return Utility.CompareValue(c.isWorkingOnJob, LogicalOperand.eq, isWorkingOnJob);
                }
                else
                {
                    Debug.LogError("isWorkingOnJob parse error");
                    return false;
                }
            case "canInterruptJob":
                if (debug) Debug.Log($"canInterruptJob {c.FirstName} {c.CurrentJob == null || c.CurrentJob.CanBeInterrupted}");
                return c.CurrentJob == null || c.CurrentJob.CanBeInterrupted;
            case "canLeave":
                if (r.parameters.Count >= 2 && bool.TryParse(r.parameters[1], out bool canLeave))
                {
                    if (scr_System_CentralControl.current.LogPrefs.DLog_Events) Debug.Log($"checking {c.FirstName} canleave {c.canLeave}, currentjob {c.CurrentJobRefID} ");
                    return Utility.CompareValue(c.canLeave, LogicalOperand.eq, canLeave);
                }
                else
                {
                    Debug.LogError("canLeave parse error");
                    return false;
                }
            case "experience":
            {
                // experience [expID] [operator] [value] -- current experience count
                if (r.parameters.Count < 4 || !Enum.TryParse<LogicalOperand>(r.parameters[2], false, out var expOp)
                    || !float.TryParse(r.parameters[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var expValue)) return false;
                c.Skills.FinalizeExperience();
                return Utility.CompareValue(c.Skills.GetExperienceLevel(r.parameters[1]), expOp, expValue);
            }
            case "isVirgin":
                // isVirgin [bodyTag] -- that body part never had a first experience (aware or unaware)
                return r.parameters.Count >= 2 && IsVirginAt(c, r.parameters[1]);
            case "isPregnant":
                return IsPregnantAny(c);
            case "isHungry":
                return c.canEat;
            case "miaGainedExperience":
            {
                // miaGainedExperience [expID] [operator] [value] -- gained since the MIA snapshot (false without one)
                if (r.parameters.Count < 4 || !Enum.TryParse<LogicalOperand>(r.parameters[2], false, out var gainOp)
                    || !float.TryParse(r.parameters[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var gainValue)) return false;
                return TryGetMIAExperienceGain(c, r.parameters[1], out int gained) && Utility.CompareValue(gained, gainOp, gainValue);
            }
            case "miaLostVirginity":
            {
                // miaLostVirginity [bodyTag] -- virgin there at the MIA snapshot, not any more
                if (r.parameters.Count < 2) return false;
                var before = c.MIASnapshot;
                return before != null && IsVirginAt(before, r.parameters[1]) && !IsVirginAt(c, r.parameters[1]);
            }
            case "miaBecamePregnant":
            {
                var before = c.MIASnapshot;
                return before != null && !IsPregnantAny(before) && IsPregnantAny(c);
            }
            case "miaExpedition":
                // miaExpedition [expeditionID] -- her MIA snapshot was taken on that expedition def
                return r.parameters.Count >= 2 && c.HasMIASnapshot && c.MIASnapshotExpeditionID == r.parameters[1];
            case "getStat":
                // getstat [statID] [operator] [value]
                float value = 0f;
                if ((r.parameters.Count >= 4 && float.TryParse(r.parameters[3], out value) || r.parameters.Count >= 3) && Enum.TryParse<LogicalOperand>(r.parameters[2], false, out var op) && c.Stats.HasStat(r.parameters[1]))
                {
                    var valueC = c.Stats.GetStatValue(r.parameters[1]);
                    return Utility.CompareValue(valueC, op, value);
                }
                else return false;
            case "CanTerminateExpedition":
                var faction = c.FactionManager.CurrentActiveParty;
                if (faction == null || !faction.Job.hasUnresolvedResult) return true;
                else return false;
            case "HasFactionID":
                if (r.parameters.Count >= 2)
                {
                    var party = c.FactionManager.CurrentParty;
                    var locked = c.FactionManager.CurrentLockedParty;
                    if (party != null && party.FactionOwnerRoot.ID == r.parameters[1]) return true;
                    else if (locked != null && locked.FactionOwnerRoot.ID == r.parameters[1]) return true;
                    foreach (var f in c.FactionManager.Factions) if (f.ID == r.parameters[1]) return true;
                }
                return false;
            case "HasActorKeyword":
                if (r.parameters.Count >= 2)
                {
                    if (c.ActorKeywords.Contains(r.parameters[1])) return true;
                    else Debug.Log($"{c.CallName} does NOT HasActorKeyword [{r.parameters[1]}], keywords [{String.Join(" ", c.ActorKeywords)}]");
                }
                return false;
            case "shouldRemainMember":
            {
                // shouldRemainMember [factionID | "@tempHome"] -- c holds a MemberType in that faction whose joinHandler says c
                // would still be admitted as it on their own merits (MemberJoinHandler.ShouldRemain), e.g. a patient who still
                // needs care when a recovery status runs out
                if (r.parameters.Count < 2) return false;
                var remainFaction = r.parameters[1] == "@tempHome" ? c.FactionManager.Faction_Home_Temporary : scr_System_CampaignManager.current.FindFactionByID(r.parameters[1]);
                if (remainFaction == null || !remainFaction.isManagedChara(c.RefID)) return false;
                var remainType = remainFaction.GetMemberType(c);
                return remainType?.joinHandler != null && remainType.joinHandler.ShouldRemain(remainFaction, remainType, c);
            }
            case "canArrangeJoinByTag":
            {
                // canArrangeJoinByTag [memberTypeTag] [optional true|false, default true] -- c already holds a MemberType tagged
                // memberTypeTag somewhere (FactionJoinUtility.FindHeldMembershipsByTag - the arrange event then offers leaving),
                // or some revealed faction c can path to lists such a MemberType as joinable and offers c an option for it,
                // enabled or disabled (FactionJoinUtility.BuildReachableJoinOptionsByTag - refusals explain themselves).
                // Pathfinds to every such faction - keep it after cheap conditions.
                if (r.parameters.Count < 2) return false;
                bool expected = r.parameters.Count < 3 || !bool.TryParse(r.parameters[2], out var exp) || exp;
                bool canArrange = FactionJoinUtility.FindHeldMembershipsByTag(c, r.parameters[1]).Count > 0
                    || FactionJoinUtility.BuildReachableJoinOptionsByTag(c, r.parameters[1], true).Count > 0;
                return canArrange == expected;
            }
            case "holdsMemberTypeByTag":
            {
                // holdsMemberTypeByTag [memberTypeTag] [optional true|false, default true] -- c holds a MemberType tagged
                // memberTypeTag in one of their own factions (FactionJoinUtility.FindHeldMembershipsByTag)
                if (r.parameters.Count < 2) return false;
                bool expected = r.parameters.Count < 3 || !bool.TryParse(r.parameters[2], out var exp) || exp;
                return (FactionJoinUtility.FindHeldMembershipsByTag(c, r.parameters[1]).Count > 0) == expected;
            }
            case "sharesHomeFaction":
            {
                // sharesHomeFaction -- c's permanent home faction is the event self's permanent home faction (e.g. the
                // player's own people, even while a temporary home such as a hospital outranks it)
                var selfHome = ev?.Self?.FactionManager.Faction_Home;
                return selfHome != null && c.FactionManager.Faction_Home == selfHome;
            }
            case "hasRecreationBooking":
            {
                // hasRecreationBooking [optional true|false, default true] -- c has a recreation booking not ended yet
                // (RecreationUtility.PendingBookings - forbidCancel ones included)
                bool expected = r.parameters.Count < 2 || !bool.TryParse(r.parameters[1], out var exp) || exp;
                return (RecreationUtility.PendingBookings(c).Count > 0) == expected;
            }
            case "NonPlayerFactionChara":
                return !c.FactionManager.HasPlayerFaction;
            case "isPartyPrisoner":
                return c.FactionManager.CurrentActiveParty != null && c.FactionManager.CurrentActiveParty.GetMemberType(c).isPrisoner;
            case "hasActorTag":
            {
                // hasActorTag [tag] -- actor tag set incl. the ACTIVE faction/party MemberType's Tags
                if (r.parameters.Count < 2) return false;
                var actorTags = new List<string>();
                UtilityEX.GetActorTag(ref actorTags, c);
                return actorTags.Contains(r.parameters[1]);
            }
            case "hasMemberType":
            {
                // hasMemberType [factionID] [memberTypeID] [optional true|false, default true]
                if (r.parameters.Count < 3) return false;
                bool expected = r.parameters.Count < 4 || !bool.TryParse(r.parameters[3], out var exp) || exp;
                var mtFaction = scr_System_CampaignManager.current.FindFactionByID(r.parameters[1]);
                bool has = mtFaction != null && mtFaction.isManagedChara(c.RefID) && MemberType.Matches(mtFaction.GetMemberType(c), r.parameters[2]);
                return has == expected;
            }
            case "skillLevel":
            {
                // skillLevel [skillID] [operator] [value] -- current skill level (Character_Trainable.GetSkillLevel)
                if (r.parameters.Count < 4 || !Enum.TryParse<LogicalOperand>(r.parameters[2], false, out var skillOp)
                    || !float.TryParse(r.parameters[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var skillValue)) return false;
                return Utility.CompareValue(c.GetSkillLevel(r.parameters[1]), skillOp, skillValue);
            }
            case "providesActivity":
            {
                // providesActivity [activityID] [optional true|false, default true] -- c's MemberType at one of their factions
                // provides that activity to others (MemberType.providedActivities) and passes its providerConditions
                if (r.parameters.Count < 2) return false;
                bool expected = r.parameters.Count < 3 || !bool.TryParse(r.parameters[2], out var exp) || exp;
                bool provides = c.FactionManager != null && c.FactionManager.Factions.Exists(fa => fa != null
                    && fa.GetMemberType(c)?.providedActivities?.Exists(a => a != null && a.ID == r.parameters[1]
                        && RecreationUtility.CanProvide(c, a)) == true);
                return provides == expected;
            }
            case "isPrisonerAtHome":
            {
                // isPrisonerAtHome [optional true|false, default true] -- the character's MemberType at any of their home
                // factions (permanent or temporary) is a prisoner type (MemberType.isPrisoner)
                bool expected = r.parameters.Count < 2 || !bool.TryParse(r.parameters[1], out var exp) || exp;
                bool prisoner = c.FactionManager != null && c.FactionManager.HomeFactions.Exists(h => h != null && h.GetMemberType(c)?.isPrisoner == true);
                return prisoner == expected;
            }
            case "isInLabor":
            {
                // isInLabor [optional true|false, default true] -- early or intense labor (not waiting for a C-section)
                bool expected = r.parameters.Count < 2 || !bool.TryParse(r.parameters[1], out var exp) || exp;
                return UtilityEX.IsInLabor(c) == expected;
            }
            case "isInIntenseLabor":
            {
                // isInIntenseLabor [optional true|false, default true]
                bool expected = r.parameters.Count < 2 || !bool.TryParse(r.parameters[1], out var exp) || exp;
                return ReproductionUtility.IsInIntenseLabor(c) == expected;
            }
            case "requiresCSection":
            {
                // requiresCSection [optional true|false, default true] -- labor found unsafe, waiting for a C-section
                bool expected = r.parameters.Count < 2 || !bool.TryParse(r.parameters[1], out var exp) || exp;
                return ReproductionUtility.RequiresCSection(c) == expected;
            }
            case "canBirthNow":
            {
                // canBirthNow [optional true|false, default true] -- resting gate of natural birth (ReproductionUtility.CanBirthNow)
                bool expected = r.parameters.Count < 2 || !bool.TryParse(r.parameters[1], out var exp) || exp;
                return ReproductionUtility.CanBirthNow(c) == expected;
            }
            case "rollLaborBirth":
                // rollLaborBirth -- birth roll of the baby in intense labor (ReproductionUtility.RollLaborBirth)
                return ReproductionUtility.RollLaborBirth(c);
            case "randomChance":
            {
                // randomChance [chance 0-1]
                if (r.parameters.Count < 2 || !float.TryParse(r.parameters[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var chance)) return false;
                return Utility.NextFloat() < chance;
            }
            case "hasTrackedJob":
            {
                // hasTrackedJob [optional job class name, "" = any] [optional true|false, default true]
                // -- c is part of a specially tracked job (e.g. a medical job, as patient or staff)
                string jobType = r.parameters.Count >= 2 ? r.parameters[1] : "";
                bool expected = r.parameters.Count < 3 || !bool.TryParse(r.parameters[2], out var exp) || exp;
                bool has = scr_System_CampaignManager.current.GetSpecialTrackedJobs(c, j => jobType == "" || j.GetType().Name == jobType).Count > 0;
                return has == expected;
            }
            case "hasEventChain":
            {
                // hasEventChain [chainID] [optional true|false, default true]
                if (r.parameters.Count < 2) return false;
                bool expected = r.parameters.Count < 3 || !bool.TryParse(r.parameters[2], out var exp) || exp;
                return scr_UpdateHandler.current.EventHandler.HasChain(r.parameters[1], c) == expected;
            }
            case "hasPendingBirth":
            {
                // hasPendingBirth [optional true|false, default true] -- any baby in any labor stage (e.g. not the last of a multiple birth)
                bool expected = r.parameters.Count < 2 || !bool.TryParse(r.parameters[1], out var exp) || exp;
                bool pending = ReproductionUtility.IsCharaInLabor(c);
                return pending == expected;
            }
            case "hasTempHomeFaction":
            {
                // hasTempHomeFaction [optional true|false, default true]
                bool expected = r.parameters.Count < 2 || !bool.TryParse(r.parameters[1], out var exp) || exp;
                return (c.FactionManager.Faction_Home_Temporary != null) == expected;
            }
            case "hasUnownedRoom":
            {
                // hasUnownedRoom [factionID] [optional room Base ID prefix] -- c is unused (only required to exist)
                if (r.parameters.Count < 2) return false;
                var roomFaction = scr_System_CampaignManager.current.FindFactionByID(r.parameters[1]);
                return roomFaction != null && roomFaction.FindUnownedRoom(r.parameters.Count >= 3 ? r.parameters[2] : "") != null;
            }
            case "isActiveFaction":
                if (r.parameters.Count < 2) return false;
                I_IsJobGiver active = c.FactionManager.CurrentActiveParty != null ? (I_IsJobGiver)c.FactionManager.CurrentActiveParty : c.FactionManager.CurrentlyActiveFaction;
                return active != null && active.FactionOwnerRoot != null && active.FactionOwnerRoot.ID == r.parameters[1];
            case "canSellCardPacks":
                return scr_System_CampaignManager.current.CanBrowseCardPacks(c);
            case "canRetailTrade":
            {
                // canRetailTrade -- c is working for (not in a party) a non-player faction that has salesInventory stock, under a
                // MemberType with an actual work shift (workModule with workCommands). Excludes patients (no workModule) and
                // visitors (command-less workModule). Off shift, CurrentlyActiveFaction falls back to home, so this also gates on-shift.
                if (c.FactionManager.CurrentActiveParty != null) return false;
                var shop = c.FactionManager.CurrentlyActiveFaction;
                if (shop == null || shop.isPlayerFaction || shop.salesInventory == null || shop.salesInventory.Inventory.Count < 1) return false;
                var shopMemberType = shop.GetMemberType(c);
                return shopMemberType != null && shopMemberType.workModule != null && shopMemberType.workModule.workCommands.Count > 0;
            }
            case "canDuel":
                // canDuel -- the duel system is loaded and c can sit at the duel menu (temporary actors cannot be picked as duelists)
                return MistEra.Duels.DuelCatalog.Available && !c.isTemporaryActor;
            case "roomHasValidCOM":
            {
                // roomHasValidCOM [comTag] -- c's room has a furniture COM tagged comTag that Job_Furniture.ValidateActor accepts for c
                if (r.parameters.Count < 2 || room == null) return false;
                foreach (var f in room.Furnitures)
                {
                    var jg = f.JobGiver;
                    if (jg == null) continue;
                    if (jg.ValidCOMs.Exists(com => com.comTags.Contains(r.parameters[1]) && jg.ValidateActor(c, com))) return true;
                }
                return false;
            }
            case "roomHasFurnitureTag":
            {
                // roomHasFurnitureTag [furnitureTag] -- c's room contains a furniture carrying furnitureTag (e.g. "retailCounter")
                if (r.parameters.Count < 2 || room == null) return false;
                foreach (var f in room.Furnitures)
                {
                    var fb = f?.FurnitureBase;
                    if (fb != null && fb.Tags != null && fb.Tags.Contains(r.parameters[1])) return true;
                }
                return false;
            }
            case "hasFactionItemCount":
                // hasFactionItemCount [factionID] [itemID] [minCount] -- c is unused (only required to exist), the check is against the named faction's inventory
                if (r.parameters.Count < 4 || !int.TryParse(r.parameters[3], out var minItemCount)) return false;
                var checkedFaction = scr_System_CampaignManager.current.FindFactionByID(r.parameters[1]);
                return checkedFaction != null && checkedFaction.Inventory.GetItemCount(r.parameters[2]) >= minItemCount;
            case "hasItemCount":
            {
                // hasItemCount [itemID] [minCount] -- checks c's active party / active faction / home inventory (matching TransferItemByKey)
                if (c == null || r.parameters.Count < 3 || string.IsNullOrEmpty(r.parameters[1])
                    || !int.TryParse(r.parameters[2], out var minCharItemCount) || minCharItemCount <= 0) return false;
                I_IsJobGiver holderFaction = c.FactionManager.CurrentActiveParty != null
                    ? c.FactionManager.CurrentActiveParty
                    : c.FactionManager.CurrentlyActiveFaction;
                if (holderFaction == null) holderFaction = c.FactionManager.Faction_Home;
                if (holderFaction == null) return false;
                if (!holderFaction.isPlayerFaction) return true;
                return holderFaction.Inventory != null
                    && holderFaction.Inventory.HasRequiredItems(new ItemEntry(r.parameters[1], "", minCharItemCount, false), 1);
            }
            case "hasPermission":
                // hasPermission [permissionID] [holderKey | "self"] [optional true|false, default true] -- c (granter) → every
                // holder: effective from any source (PermissionService.Query). Read-only.
            case "hasPermissionGrant":
                // hasPermissionGrant [permissionID] [holderKey | "self"] [optional true|false, default true] -- c (granter) →
                // every holder: an explicit grant record within its lifetime exists (a Normal one counts even while its
                // relationship prerequisites are unmet). Relationship / pride / service sources do not count.
            case "meetsPermissionRequirements":
                // meetsPermissionRequirements [permissionID] [holderKey | "self"] [optional true|false, default true] -- c
                // (granter) → every holder: the permission's required relationship tags are present.
            case "acceptsPermissionRequest":
            case "canRequestPermission":
                // [condition, permissionID, holderKey | "self", optional bool]: shared request eligibility;
                // acceptsPermissionRequest additionally checks the adjusted deterministic requirements.
                return CheckPermissionCondition(r, ev, c);
            case "canDeflate":
            {
                // canDeflate [optional bodypartTag] -- true if any matching body_internal part canDeflate
                string tag = r.parameters.Count >= 2 ? r.parameters[1] : "";
                var internals = c.Body.Internals;
                for (int i = 0; i < internals.Count; i++)
                {
                    var part = internals[i];
                    if (tag != "" && !part.hasTag(tag)) continue;
                    if (part.canDeflate) return true;
                }
                return false;
            }
            case "wouldDeflate":
            {
                // wouldDeflate [bodypartTag, fullDeflate]: actual positive removal, without changing contents.
                if (r.parameters.Count != 3 || !bool.TryParse(r.parameters[2], out var fullDeflate)
                    || c.Body == null) return false;
                string tag = r.parameters[1];
                foreach (var part in c.Body.Internals)
                {
                    if (tag != "" && !part.hasTag(tag)) continue;
                    if (part.WouldDeflate(fullDeflate)) return true;
                }
                return false;
            }
            case "canFullyDeflate":
            {
                // canFullyDeflate [optional bodypartTag] -- true if any matching body_internal part canFullyDeflate
                string tag = r.parameters.Count >= 2 ? r.parameters[1] : "";
                var internals = c.Body.Internals;
                for (int i = 0; i < internals.Count; i++)
                {
                    var part = internals[i];
                    if (tag != "" && !part.hasTag(tag)) continue;
                    if (part.canFullyDeflate) return true;
                }
                return false;
            }
            case "canAct":
                return c.canAct;
            case "isTimeStopped":
                return c.isTimeStopped;
            case "wouldDeflateAny":
                return HasShowerExpellableContents(c);
            case "hasHand":
            {
                bool wantHand = r.parameters.Count < 2 || !r.parameters[1].Equals("false", StringComparison.OrdinalIgnoreCase);
                return (c.Body != null && c.Body.HasHand) == wantHand;
            }
            case "needsShower":
            {
                bool wantShower = r.parameters.Count < 2 || !r.parameters[1].Equals("false", StringComparison.OrdinalIgnoreCase);
                return c.needsShower == wantShower;
            }
            case "statusEXGte":
            {
                if (r.parameters.Count < 3 || string.IsNullOrEmpty(r.parameters[1])) return false;
                if (!float.TryParse(r.parameters[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float minVal)) return false;
                var st = c.Stats?.FindStatusEXByExactID(r.parameters[1]);
                return st != null && st.Severity >= minVal;
            }
            case "statusEXLte":
            {
                if (r.parameters.Count < 3 || string.IsNullOrEmpty(r.parameters[1])) return false;
                if (!float.TryParse(r.parameters[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float maxVal)) return false;
                var st = c.Stats?.FindStatusEXByExactID(r.parameters[1]);
                return st != null && st.Severity <= maxVal;
            }
            case "isQuietOneOnOne":
            {
                bool expected = r.parameters.Count < 2 || !r.parameters[1].Equals("false", StringComparison.OrdinalIgnoreCase);
                return IsRoomQuietOneOnOne(room) == expected;
            }
            case "isHostileAttitude":
            {
                bool expected = r.parameters.Count < 2 || !r.parameters[1].Equals("false", StringComparison.OrdinalIgnoreCase);
                return (c.Relationships != null && c.Relationships.IsHostileAttitude()) == expected;
            }
            case "isNegativeAttitude":
            {
                bool expected = r.parameters.Count < 2 || !r.parameters[1].Equals("false", StringComparison.OrdinalIgnoreCase);
                return (c.Relationships != null && c.Relationships.IsNegativeAttitude()) == expected;
            }
            case "isAfraidAttitude":
            {
                bool expected = r.parameters.Count < 2 || !r.parameters[1].Equals("false", StringComparison.OrdinalIgnoreCase);
                string attId = c.Relationships?.GetCurrentAttitude()?.ID;
                bool isAfraid = attId == "character_attitude_afraid" || attId == "character_attitude_terrified";
                return isAfraid == expected;
            }
            case "hasCompromisingRecording":
            {
                if (r.parameters.Count < 2 || !TryResolveExecTargets(ev, r.parameters[1], out var recHolders)
                    || recHolders == null || recHolders.Count == 0 || recHolders[0] == null)
                    return false;
                return HasCompromisingRecordingOf(recHolders[0], c);
            }
            case "hasPhysicalAdvantage":
            {
                if (r.parameters.Count < 2 || !TryResolveExecTargets(ev, r.parameters[1], out var physCoercers)
                    || physCoercers == null || physCoercers.Count == 0 || physCoercers[0] == null)
                    return false;
                return HasPhysicalAdvantageOver(physCoercers[0], c);
            }
            case "hasAuthorityOver":
            {
                if (r.parameters.Count < 2 || !TryResolveExecTargets(ev, r.parameters[1], out var authHolders)
                    || authHolders == null || authHolders.Count == 0 || authHolders[0] == null || authHolders[0] == c)
                    return false;
                return authHolders[0].Relationships?.PeekRelationshipWith(c)?.HasRelationshipType(AuthorityOverRelationshipTypeIDs) == true;
            }
            case "hasDebtOrSecretLeverage":
            {
                if (r.parameters.Count < 2 || !TryResolveExecTargets(ev, r.parameters[1], out var levHolders)
                    || levHolders == null || levHolders.Count == 0 || levHolders[0] == null || levHolders[0] == c)
                    return false;
                var levRel = c.Relationships?.PeekRelationshipWith(levHolders[0]);
                if (levRel == null) return false;
                var levMgr = levRel.Manager ?? c.Relationships;
                return levMgr != null
                    && (levMgr.GetKojoVariable(false, levRel, "owed_debt") > 0
                        || levMgr.GetKojoVariable(false, levRel, "known_secret") > 0);
            }
            case "cookedMealTogether":
            {
                if (r.parameters.Count < 2 || !TryResolveExecTargets(ev, r.parameters[1], out var cookPartners)
                    || cookPartners == null || cookPartners.Count == 0 || cookPartners[0] == null || cookPartners[0] == c)
                    return false;
                var fac = c.CurrentRoom?.FactionOwner as Manageable;
                if (fac?.MealManager == null || scr_System_Time.current == null) return false;
                int hour = scr_System_Time.current.getCurrentTime().Hour;
                return fac.MealManager.CookedTogetherAtHour(hour, c.RefID, cookPartners[0].RefID);
            }
            case "relScoreGte":
            {
                if (r.parameters.Count < 4) return false;
                if (!TryResolveExecTargets(ev, r.parameters[1], out var relTargets) || relTargets == null || relTargets.Count == 0 || relTargets[0] == null)
                    return false;
                if (!Enum.TryParse<RelationshipScoreType>(r.parameters[2], out var scoreType) || scoreType == RelationshipScoreType.None)
                    return false;
                if (!float.TryParse(r.parameters[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float minVal))
                    return false;
                var rel = c.Relationships?.PeekRelationshipWith(relTargets[0]);
                if (rel == null) return minVal <= 0f;
                float cur = scoreType switch
                {
                    RelationshipScoreType.Goodwill => rel.Goodwill,
                    RelationshipScoreType.Badwill => rel.Badwill,
                    RelationshipScoreType.Trust => rel.Trust,
                    RelationshipScoreType.Fear => rel.Fear,
                    RelationshipScoreType.Desire => rel.Desire,
                    _ => 0f
                };
                return cur >= minVal;
            }
            case "isHighLust":
            {
                bool want = r.parameters.Count < 2 || !r.parameters[1].Equals("false", StringComparison.OrdinalIgnoreCase);
                return c.IsHighLust == want;
            }
            case "canInitiateAwakeBedtimeActivity":
                return c == scr_System_CampaignManager.current.Player || c.Race?.ID == "humanRace_human";
            case "hasInvitedSexInRoom":
            {
                bool want = r.parameters.Count < 2 || !r.parameters[1].Equals("false", StringComparison.OrdinalIgnoreCase);
                return (SleepSexUtility.FindInvitedSexSceneInRoom(c) != null) == want;
            }
            case "hasUninvitedSexInRoom":
            {
                bool want = r.parameters.Count < 2 || !r.parameters[1].Equals("false", StringComparison.OrdinalIgnoreCase);
                return (SleepSexUtility.FindUninvitedSexSceneInRoom(c) != null) == want;
            }
            case "stEnPercentGte":
            {
                float minPct = 0.5f;
                if (r.parameters.Count >= 2)
                    float.TryParse(r.parameters[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out minPct);
                bool stOk = c.Stats?.Stamina != null && c.Stats.Stamina.ValuePercentile + 1e-4f >= minPct;
                bool enOk = c.Stats?.Energy != null && c.Stats.Energy.ValuePercentile + 1e-4f >= minPct;
                return stOk && enOk;
            }
            case "hasLubeFor":
            {
                if (r.parameters.Count < 3 || !TryResolveExecTargets(ev, r.parameters[1], out var lubeTargets)
                    || lubeTargets == null || lubeTargets.Count == 0 || lubeTargets[0] == null) return false;
                return SleepSexUtility.HasLubeItem(c, lubeTargets[0], r.parameters[2]);
            }
            case "wantSexWith":
            {
                if (r.parameters.Count < 2 || !TryResolveExecTargets(ev, r.parameters[1], out var sexTargets)
                    || sexTargets == null || sexTargets.Count == 0) return false;
                bool want = r.parameters.Count < 3 || !r.parameters[2].Equals("false", StringComparison.OrdinalIgnoreCase);
                bool anyMatch = false;
                for (int i = 0; i < sexTargets.Count; i++)
                {
                    if (c.WantSexWith(sexTargets[i])) { anyMatch = true; break; }
                }
                return anyMatch == want;
            }
            case "hasSexualRelationshipWith":
            {
                if (r.parameters.Count < 2 || !TryResolveExecTargets(ev, r.parameters[1], out var relTargets)
                    || relTargets == null || relTargets.Count != 1 || relTargets[0] == null || relTargets[0] == c) return false;
                var rel = c.Relationships?.PeekRelationshipWith(relTargets[0]);
                return rel != null && (rel.HasRelationshipType(Character_Trainable.SexualRelationshipTypeIDs) || rel.HasPermission_Intimacy_High());
            }
            case "canExecuteCOM":
            {
                // canExecuteCOM [comID, receiverKey ("" or "none" for solo), optional "autoUndress"|"true"]
                if (r.parameters.Count < 2 || string.IsNullOrEmpty(r.parameters[1])) return false;
                var comDef = scr_System_Serializer.current?.MasterList?.COMs?.GetByID(r.parameters[1]);
                if (comDef == null) return false;
                string recvKey = r.parameters.Count >= 3 ? r.parameters[2] : "";
                bool autoUndress = r.parameters.Count >= 4 && (r.parameters[3] == "autoUndress" || r.parameters[3] == "true");
                bool solo = string.IsNullOrEmpty(recvKey) || recvKey == "none";
                List<int> recvRefs;
                Job checkJob;
                if (solo)
                {
                    recvRefs = new List<int>();
                    checkJob = c.InteractionJob;
                }
                else
                {
                    if (!TryResolveExecTargets(ev, recvKey, out var recvList) || recvList == null || recvList.Count != 1 || recvList[0] == null || recvList[0] == c)
                        return false;
                    recvRefs = new List<int>() { recvList[0].RefID };
                    checkJob = recvList[0].InteractionJob;
                }
                if (checkJob == null || checkJob.ParentRoom == null) return false;
                var pkg = comDef.MakePackage(checkJob, new List<int>() { c.RefID }, recvRefs, -1);
                if (pkg == null) return false;
                pkg.IgnoreStatCost = true;
                pkg.AllowAutoUndress = autoUndress;
                return pkg.Validate();
            }
            case "appendStringEquals":
            {
                // appendStringEquals [key, expectedValue]
                if (r.parameters.Count < 3 || string.IsNullOrEmpty(r.parameters[1])) return false;
                return string.Equals(GetFirstAppendString(ev, r.parameters[1]), r.parameters[2], StringComparison.Ordinal);
            }
            default:
                return true;
        }
    }

    /// <summary>
    /// To prevent recursive generation, some target scoping will forbid temporary actors.
    /// </summary>
    /// <param name="scope"></param>
    /// <param name="ev"></param>
    /// <param name="self"></param>
    /// <param name="library"></param>
    /// <returns></returns>
    public static bool FindTargets(EventScope_Target scope, EventInstance ev, Character_Trainable self, ref Dictionary<string, List<Character_Trainable>> library)
    {
        if (scope.refKeys.Count < 1) return false;

        var list = new List<Character_Trainable>();

        // stopAtMaxTargetCount: candidates walked in random order, the search ends once maxTargetCount are found;
        // orderBy "friendliness": self's friendliest first (ties random) - the found list keeps that order
        bool stopAtMax = scope.stopAtMaxTargetCount && scope.maxTargetCount > 0;
        bool byFriendliness = scope.orderBy == "friendliness" && self?.Relationships != null;
        IEnumerable<Character_Trainable> Ordered(IEnumerable<Character_Trainable> source)
        {
            if (source == null) return Enumerable.Empty<Character_Trainable>();
            if (!stopAtMax && !byFriendliness) return source;
            var copy = new List<Character_Trainable>(source);
            Utility.Shuffle(copy);
            if (byFriendliness) return copy.OrderByDescending(c => self.Relationships.PeekRelationshipWith(c)?.Friendliness_Raw ?? 0f).ToList();
            return copy;
        }
        bool Full() { return stopAtMax && list.Count >= scope.maxTargetCount; }

        if (scope.baseScope != TargetScope.None)
        {
            Room_Instance room = null;
            List<Character_Trainable> charaRefs = null;

            switch (scope.baseScope)
            {
                case TargetScope.CurrentTarget:
                    var currentTarget = RemoteCommunicationUtility.ActiveRemoteTarget ?? scr_System_CampaignManager.current.CurrentTarget;
                    if (currentTarget != null)
                    {
                        bool isvalid = true;
                        foreach (var cond in scope.chara_conditions) if (!isValid(cond, ev, currentTarget)) isvalid = false;
                        if (isvalid && !list.Contains(currentTarget)) list.Add(currentTarget);
                    }
                    break;
                case TargetScope.FactionMembersWithMemberType:
                    if (scope.extraScopeArguments.Count >= 2)
                    {
                        var memberFaction = scr_System_CampaignManager.current.FindFactionByID(scope.extraScopeArguments[0]);
                        if (memberFaction != null)
                        {
                            foreach (var chara in Ordered(memberFaction.ManagedChara))
                            {
                                if (Full()) break;
                                if (chara == null || !MemberType.Matches(memberFaction.GetMemberType(chara), scope.extraScopeArguments[1])) continue;
                                bool isvalid = true;
                                foreach (var cond in scope.chara_conditions) if (!isValid(cond, ev, chara)) isvalid = false;
                                if (isvalid && !list.Contains(chara)) list.Add(chara);
                            }
                        }
                    }
                    break;
                case TargetScope.FactionMembers:
                    if (scope.extraScopeArguments.Count >= 1)
                    {
                        var factionArg = scope.extraScopeArguments[0];
                        Manageable membersOf = factionArg == "@selfTempHome" ? self?.FactionManager.Faction_Home_Temporary
                            : factionArg == "@selfActiveFaction" ? self?.FactionManager.CurrentlyActiveFaction
                            : factionArg == "@selfHomeFaction" ? (self != null && self.FactionManager.HomeFactions.Count > 0 ? self.FactionManager.HomeFactions[0] : null)
                            : factionArg == "@selfHomeFactionStrict" ? self?.FactionManager.Faction_Home
                            : factionArg == "@selfWorkFaction" ? (self != null && self.FactionManager.WorkFactions.Count > 0 ? self.FactionManager.WorkFactions[0] : null)
                            : scr_System_CampaignManager.current.FindFactionByID(factionArg);
                        if (membersOf != null)
                        {
                            foreach (var chara in Ordered(membersOf.ManagedChara))
                            {
                                if (Full()) break;
                                if (chara == null) continue;
                                bool isvalid = true;
                                foreach (var cond in scope.chara_conditions) if (!isValid(cond, ev, chara)) isvalid = false;
                                if (isvalid && !list.Contains(chara)) list.Add(chara);
                            }
                        }
                    }
                    break;
                case TargetScope.RefID_FromSelfKojoVariable:
                    if (self != null && scope.extraScopeArguments.Count >= 1)
                    {
                        var refVarID = scope.extraScopeArguments[0];
                        var selfRel = self.Relationships.FindRelationshipWith(self);
                        if (selfRel != null && self.Relationships.GetKojoVariableExist(false, selfRel, refVarID))
                        {
                            int storedRef = self.Relationships.GetKojoVariable(false, selfRel, refVarID);
                            var stored = scr_System_CampaignManager.current.FindInstanceByID(storedRef);
                            if (stored == null)
                            {
                                Debug.LogWarning($"RefID_FromSelfKojoVariable: {self.CallName}'s {refVarID} holds RefID {storedRef}, no such character (event {ev?.CurrentEventID})");
                            }
                            else
                            {
                                bool isvalid = true;
                                foreach (var cond in scope.chara_conditions) if (!isValid(cond, ev, stored)) isvalid = false;
                                if (isvalid && !list.Contains(stored)) list.Add(stored);
                            }
                        }
                    }
                    break;
                case TargetScope.CampaignRole_Unrestricted:
                {
                    var actor = FindCampaignRole(scope.extraScopeArguments);
                    if (actor == null || list.Contains(actor)) break;
                    bool valid = true;
                    foreach (var cond in scope.chara_conditions)
                        if (!isValid(cond, ev, actor)) { valid = false; break; }
                    if (valid) list.Add(actor);
                    break;
                }
                case TargetScope.BaseID_Unrestricted:
                    if (scope.extraScopeArguments.Count >= 1)
                    {
                        var candidates = scr_System_CampaignManager.current.HasInstanceCharaWithBaseID(scope.extraScopeArguments[0]);
                        if (candidates != null && !list.Contains(candidates)) list.Add(candidates);
                    }
                    break;
                case TargetScope.AllCharaInSelfRoom:
                    if (self == null) return false;
                    room = scr_System_CampaignManager.current.GetCharaRoomInstance(self.RefID);
                    charaRefs = room == null ? new List<Character_Trainable>() : scr_System_CampaignManager.current.CharaInRoom(room.RefID);
                    foreach (var chara in Ordered(charaRefs))
                    {
                        if (Full()) break;
                        if (!MapUtility.CanSee(self, chara)) continue;   // behind a stall's door (room divider)
                        bool isvalid = true;
                        foreach (var cond in scope.chara_conditions) if (!isValid(cond, ev, chara)) isvalid = false;
                        if (!isvalid) continue;
                        if (!list.Contains(chara)) list.Add(chara);
                    }
                    break;
                case TargetScope.AllCharaInSelfRoom_ExcludeSelf:
                    if (self == null) return false;
                    room = scr_System_CampaignManager.current.GetCharaRoomInstance(self.RefID);
                    charaRefs = room == null ? new List<Character_Trainable>() : scr_System_CampaignManager.current.CharaInRoom(room.RefID);
                    bool explicitlyTargetsPlayer = false;
                    if (scope.chara_conditions != null)
                    {
                        for (int ci = 0; ci < scope.chara_conditions.Count; ci++)
                        {
                            var cond = scope.chara_conditions[ci];
                            if (cond?.parameters != null && cond.parameters.Count > 0 && cond.parameters[0] == "isPlayer")
                            {
                                explicitlyTargetsPlayer = true;
                                break;
                            }
                        }
                    }
                    foreach (var chara in Ordered(charaRefs))
                    {
                        if (Full()) break;
                        if (chara == self) continue;
                        // came along with self: teammates or the carried (TravelsTogether - both mechanisms),
                        // unless the scope explicitly targets the player (e.g. a party follower reacting to entering the player's room).
                        if (!explicitlyTargetsPlayer && scr_System_CampaignManager.current.TravelsTogether(self, chara)) continue;
                        if (!MapUtility.CanSee(self, chara)) continue;   // behind a stall's door (room divider)
                        bool isvalid = true;
                        foreach (var cond in scope.chara_conditions) if (!isValid(cond, ev, chara)) isvalid = false;
                        if (!isvalid) continue;
                        if (!list.Contains(chara))
                        {
#if UNITY_EDITOR
                            if (scr_System_CentralControl.current.LogPrefs.DLog_Events) Debug.Log($"Chara {chara.FirstName} satisfy condition {scope.baseScope}");
#endif
                            list.Add(chara);
                        }
                    }
                    break;
                case TargetScope.ScopeWithinRef:
                    if (scope.extraScopeArguments.Count >= 1)
                    {
                        if (ev.Targets.TryGetValue(scope.extraScopeArguments[0], out var possibleRefs))
                        {
                            foreach (var chara in Ordered(possibleRefs))
                            {
                                if (Full()) break;
                                bool isvalid = true;
                                foreach (var cond in scope.chara_conditions) if (!isValid(cond, ev, chara)) isvalid = false;
                                if (!isvalid) continue;
                                if (!list.Contains(chara))
                                {
#if UNITY_EDITOR
                                    if (scr_System_CentralControl.current.LogPrefs.DLog_Events) Debug.Log($"Chara {chara.FirstName} satisfy condition {scope.baseScope}");
#endif
                                    list.Add(chara);
                                }
                            }
                        }

                    }
                    break;
                case TargetScope.ScopeInRoomExceptRef:
                    //Debug.Log("ScopeInRoomExceptRef");
                    if (scope.extraScopeArguments.Count >= 1)
                    {
                        if (ev.Targets.TryGetValue(scope.extraScopeArguments[0], out var locationRef))
                        {
                            Dictionary<Room_Instance, int> roomRegistry = new Dictionary<Room_Instance, int>();
                            foreach(var chara in locationRef)
                            {

                                var loc = scr_System_CampaignManager.current.Map.FindRoomByChara(chara.RefID);
                                if (roomRegistry.ContainsKey(loc)) roomRegistry[loc] += 1;
                                else roomRegistry.Add(loc, 1);
                            }
                            if (locationRef.Count < 1)
                            {
                                Debug.LogError($"Cannot find locationRef");
                            }
                            room = Utility.GetMaxWeightInDict(roomRegistry);
                            charaRefs = room == null ? new List<Character_Trainable>() : room.RoomChara;
                            //Debug.Log($"ScopeInRoomExceptRef with Chara {String.Join("|",room.RoomCharaRefs)}");
                            foreach (var chara in Ordered(charaRefs))
                            {
                                if (Full()) break;
                                if (locationRef.Contains(chara))
                                {
                                    //Debug.Log($"ScopeInRoomExceptRef locationref conflict");
                                    continue;
                                }
                                // in the room but behind a stall's door (room divider blocking visibility) from every reference character
                                bool seen = false;
                                for (int li = 0; li < locationRef.Count && !seen; li++) seen = MapUtility.CanSee(locationRef[li], chara);
                                if (!seen) continue;
                                if (chara.CurrentJob != null && !chara.CurrentJob.CanBeInterrupted)
                                {
                                   // Debug.Log($"{chara.CallName} current job non null and CANNOT BE INTERRUPTED, jobRef {chara.CurrentJob.RefID}, jobName {chara.CurrentJob.DisplayName}");
                                    continue;
                                }
                                bool isvalid = true;
                                foreach (var cond in scope.chara_conditions) if (!isValid(cond, ev, chara)) isvalid = false;
                                if (!isvalid)
                                {
                                   // Debug.Log($"{chara.CallName} rejected by chara_conditions");
                                    continue;
                                }
                                if (!list.Contains(chara))
                                {
    #if UNITY_EDITOR
                                    if (scr_System_CentralControl.current.LogPrefs.DLog_Events) Debug.Log($"Chara {chara.FirstName} satisfy condition {scope.baseScope}");
    #endif
                                    list.Add(chara);
                                }
                            }
                            if (room == null)
                            {
                                Debug.LogError($"Cannot find room");
                            }
                        }
                        else
                        {
                            Debug.LogError($"Cannot find locationRef for targets {String.Join("|", scope.extraScopeArguments[0])}");
                        }
                    }
                    else
                    {
                        Debug.LogError($"Error ScopeInRoomExceptRef lacking extrascopearguments for [{String.Join("|",scope.extraScopeArguments)}]");
                    }
                    break;
                case TargetScope.PartyMembersOfRef:
                    if (scope.extraScopeArguments.Count >= 1 && ev != null && ev.Targets.TryGetValue(scope.extraScopeArguments[0], out var partyAnchors) && partyAnchors != null)
                    {
                        var anchor = partyAnchors.Find(x => x != null);
                        string partyTypeFilter = scope.extraScopeArguments.Count >= 2 ? scope.extraScopeArguments[1] : "";
                        var candidates = new List<Character_Trainable>();
                        if (anchor != null && ev.TryGetPartyMemberSnapshot(anchor.RefID, partyTypeFilter, out var snapshot))
                        {
                            foreach (var member in snapshot) candidates.Add(scr_System_CampaignManager.current.FindInstanceByID(member));
                        }
                        else if (anchor?.FactionManager.CurrentActiveParty is Manageable_Party memberParty)
                        {
                            foreach (var chara in memberParty.ManagedChara)
                                if (chara != null && (partyTypeFilter == "" || MemberType.Matches(memberParty.GetMemberType(chara), partyTypeFilter))) candidates.Add(chara);
                        }
                        foreach (var chara in Ordered(candidates))
                        {
                            if (Full()) break;
                            if (chara == null || partyAnchors.Contains(chara)) continue;
                            bool isvalid = true;
                            foreach (var cond in scope.chara_conditions) if (!isValid(cond, ev, chara)) isvalid = false;
                            if (isvalid && !list.Contains(chara)) list.Add(chara);
                        }
                    }
                    break;
                case TargetScope.SelfRelationships:
                    if (self?.Relationships == null) return false;
                    foreach (var chara in Ordered(self.Relationships.GetRelationTargets(scope.extraScopeArguments, scope.requireRelationshipTags)))
                    {
                        if (Full()) break;
                        if (chara == null || chara == self) continue;
                        bool isvalid = true;
                        foreach (var cond in scope.chara_conditions) if (!isValid(cond, ev, chara)) isvalid = false;
                        if (isvalid && !list.Contains(chara)) list.Add(chara);
                    }
                    break;

                default: break;
            }
        }

        // if scoped target exceed max count, check if allow failure
        if (scope.minTargetCount != -1 && list.Count < scope.minTargetCount) return scope.allowEventOnMinTargetCountMiss;
        // an early-stopped search never holds more than maxTargetCount - "too many" can't be judged, so never fails
        if (!stopAtMax && scope.maxTargetCount != -1 && list.Count > scope.maxTargetCount && !scope.pickAmongValidTargets) return scope.allowEventOnMinTargetCountMiss;
        if (!stopAtMax && scope.mustHaveMoreValidTargets && list.Count >= scope.maxTargetCount && !scope.pickAmongValidTargets) return scope.allowEventOnMinTargetCountMiss;

        // an ordered list keeps its top maxTargetCount instead of a random pick
        if (scope.pickAmongValidTargets && byFriendliness && scope.maxTargetCount >= 0 && list.Count > scope.maxTargetCount) list.RemoveRange(scope.maxTargetCount, list.Count - scope.maxTargetCount);
        else if (scope.pickAmongValidTargets) Utility.FilterRandXInList(list, scope.maxTargetCount);
        foreach(var key in scope.refKeys)
        {
            if (!library.TryGetValue(key, out var bound))
            {
                bound = new List<Character_Trainable>();
                library.Add(key, bound);
            }
            bound.AddRange(list);
            Utility.DistinctInPlace(bound);
        }
        ev.RelevantActors = null;
        return true;
    }

    public static bool isValid(Event.EventEntry.Options op, EventInstance owner)
    {
        if (op.IsDisabled) return false;
        foreach (var c in op.conditions) if (!c.isValid()) return false;
        foreach (var cond in op.self_chara_conditions) if (!isValid(cond, owner, owner.Self)) return false;
        foreach (var kvp in op.target_chara_conditions)
        {
            if (op.boundTarget != null && !string.IsNullOrEmpty(op.bindTargetKey) && kvp.Key == op.bindTargetKey)
            {
                foreach (var cond in kvp.Value) if (!isValid(cond, owner, op.boundTarget)) return false;
                continue;
            }
            if (!owner.Targets.ContainsKey(kvp.Key) || owner.Targets[kvp.Key].Count < 1)
            {
                //Debug.LogError($"EventInstance {owner.Name} does not contain scoped target Key [{kvp.Key}] or count < 1, isGenerated? {owner.generated}");
                return false;
            }
            foreach (var c in owner.Targets[kvp.Key])
            {
                foreach (var cond in kvp.Value) if (!isValid(cond, owner, c)) return false;
            }
        }
        return true;
    }

    public static void Execute(EventInstance owner, Event.EventEntry ev)
    {
        if (ev is Event.EventEntry.EventEntry_Line) Execute(owner, ev as Event.EventEntry.EventEntry_Line);
        else if (ev is Event.EventEntry.EventEntry_Question) Execute(owner, ev as Event.EventEntry.EventEntry_Question);
        else if (ev is Event.EventEntry.EventEntry_Branch) Execute(owner, ev as Event.EventEntry.EventEntry_Branch);
        else if (ev is Event.EventEntry.EventEntry_InputField) Execute(owner, ev as Event.EventEntry.EventEntry_InputField);
        else Debug.LogError("eventutility error cannot parse");
    }

    public static void Execute(EventInstance owner, Event.EventEntry.EventEntry_Line block)
    {

#if UNITY_EDITOR
        if (scr_System_CentralControl.current.LogPrefs.DLog_Events) Debug.Log($"Executing entry {block.line}, isvisible? {owner.isVisible}");
#endif
        // display line


        EventLineSnapshot parsed = null;
        UISpec snap = null;
        if (owner.isVisible && block.line != "")
        {
            bool rA = !owner.isPlayerRelated;

            // snapshot before this entry's own Results run, so a SetBGImage attached here only affects entries printed after it
            snap = owner.CurrentUISpec.Overwrite(block.UISpec);
            ResolveCommandTags(owner, snap);
            // sticky fields (e.g. bgImagePath) this entry overrides become the new running default for entries after it
            block.UISpec.PersistInto(owner.CurrentUISpec);

            // queued before Results so the line still displays ahead of anything they log; its text is resolved
            // right after them (parsed, below) - by display time later entries may have reassigned targets/append strings
            owner.QueueEventHeader(block.line);
            scr_UpdateHandler.current.AddEventCallback(() => scr_System_CampaignManager.current.AddLog_Line(owner, block, rA, false, snap, parsed));
            //scr_System_CampaignManager.current.AddLog_Line(owner, content, false);
        }

        foreach(var i in block.Results) Execute(owner, i);

        if (snap != null) parsed = EventLineSnapshot.Take(owner, block.line, block.tooltip, snap);
        if (parsed != null)
        {
            EraDuelTiming.LineReady(owner);
            owner.duelLine?.Invoke(parsed.content);
        }

        // silent: the line goes into the expedition log entry - parsed after its Results, as the visible path parses at display time
        if (owner.silent && block.line != "") owner.SilentSink?.AddLine(UtilityEX.ParseEventEntry(owner, block.line));

        owner.LoadNext(block.nextEventID, block.nextEntryLabel);
        owner.Notify(EventStatus.running);
    }

    static void ContinueEmptyQuestion(EventInstance owner, Event.EventEntry.EventEntry_QuestionCommands question)
    {
        if (string.IsNullOrEmpty(question.onEmpty))
        {
            owner.Terminate($"Command question {question.label} has no usable choice or onEmpty destination");
            return;
        }
        owner.LoadNext(label: question.onEmpty);
        // The current entry still reports waiting. Resume it just like an answered question.
        owner.Notify(EventStatus.running, true);
    }

    public static List<Event.EventEntry.Options> ExpandOptions(EventInstance owner, Event.EventEntry.EventEntry_Question block)
    {
        if (!(block is Event.EventEntry.EventEntry_QuestionCommands query))
            return ExpandOptions(owner, block.options, block.loadOptionsKey, block.loadOptionsResults);
        if (query.resolvedOptions != null) return query.resolvedOptions;

        var options = QuestionCommandResolver.Resolve(owner, query);
        foreach (var op in options)
        {
            if (query.commandAliases.ContainsKey(op.selectedCOM.ID) && string.IsNullOrEmpty(op.option) && !string.IsNullOrEmpty(query.commandLabelPrefix))
            {
                string label = query.commandLabelPrefix + op.commandAlias;
                if (LocalizeDictionary.HasKey(label)) op.option = label;
            }
            query.commandPortraitTags.TryGetValue(op.commandAlias, out op.commandTags);
        }
        options.AddRange(query.options);
        return ExpandOptions(owner, options, block.loadOptionsKey, block.loadOptionsResults, commandQuestion: true);
    }

    static string ResolveCommandID(EventInstance owner, EventAPPreview preview) =>
        string.IsNullOrEmpty(preview.comKey) ? preview.com : GetFirstAppendString(owner, preview.comKey);

    static void StoreCommand(EventInstance owner, Event.EventEntry.Options op)
    {
        string key = op.commandStoreKey;
        var doer = ResolvePreviewActor(owner, op, op.commandDoer);
        var receiver = ResolvePreviewActor(owner, op, op.commandReceiver);
        // Capture both before assigning either target. A question may reuse its own previous bindings.
        owner.Targets[key + "_doer"] = new List<Character_Trainable> { doer };
        if (receiver != null) owner.Targets[key + "_receiver"] = new List<Character_Trainable> { receiver };
        else owner.Targets.Remove(key + "_receiver");
        var values = owner.AppendStrings;
        values[key + "_com"] = new List<string> { op.selectedCOM.ID };
        if (op.apPreviews[0].ignoreRequireExisting)
            values[key + "_com_direct"] = new List<string> { op.selectedCOM.ID };
        else values.Remove(key + "_com_direct");
        values[key + "_doer"] = new List<string> { op.commandDoer };
        values[key + "_receiver"] = new List<string> { op.commandReceiver ?? "" };
        values[key + "_alias"] = new List<string> { op.commandAlias };
        if (op.commandSelectionOnly && !string.IsNullOrEmpty(op.commandRoute))
            values[key + "_label"] = new List<string> { op.commandRoute };
        values[key + "_name"] = new List<string> { op.commandName };
        values[key + "_tags"] = op.commandTags == null ? new List<string>() : new List<string>(op.commandTags);
    }

    static void ResolveCommandTags(EventInstance owner, UISpec snapshot)
    {
        var tags = snapshot.SelfTags;
        for (int i = tags.Count - 1; i >= 0; i--)
        {
            string tag = tags[i];
            if (string.IsNullOrEmpty(tag) || tag[0] != '$' || !tag.EndsWith("_tags$", StringComparison.Ordinal)) continue;
            tags.RemoveAt(i);
            if (owner.AppendStrings.TryGetValue(tag.Substring(1, tag.Length - 2), out var selected))
                tags.InsertRange(i, selected);
        }
    }

    public static void Execute(EventInstance owner, Event.EventEntry.EventEntry_Question block)
    {

#if UNITY_EDITOR
        if (scr_System_CentralControl.current.LogPrefs.DLog_Events) Debug.Log($"Executing entry {block.question} isVisible {owner.isVisible}");
#endif

        // silent runs never wait for input (an invisible question without options would stall forever)
        if (owner.silent)
        {
            owner.Terminate($"silent run reached question [{block.question}]");
            return;
        }

        if (block is Event.EventEntry.EventEntry_QuestionCommands commands)
        {
            var choices = ExpandOptions(owner, commands);
            if (!choices.Exists(op => isValid(op, owner)))
            {
                ContinueEmptyQuestion(owner, commands);
                return;
            }
            block = commands.ForDisplay(choices);
        }

        if (block.npcDecides && owner.Self != null && owner.Self != scr_System_CampaignManager.current.Player
            && !SleepSexUtility.RequiresPlayerChoice(owner))
        {
            NpcDecide(owner, block);
            return;
        }

        if (owner.isVisible)
        {
            var snap = owner.CurrentUISpec.Overwrite(block.UISpec);
            ResolveCommandTags(owner, snap);
            block.UISpec.PersistInto(owner.CurrentUISpec);
            owner.QueueEventHeader();
            scr_UpdateHandler.current.AddEventCallback(() => scr_System_CampaignManager.current.AddLog_Question(owner, block, false, snap));
            //scr_System_CampaignManager.current.AddLog_Question(owner, block, false);
            owner.Notify(EventStatus.waiting);
        }
        else
        {
#if UNITY_EDITOR
            Debug.LogError($"Event {owner.Name} questionbox {block.Name} not visible to player! calling default cancel");
#endif
            var def = block is Event.EventEntry.EventEntry_QuestionCommands qc
                ? qc.resolvedOptions.Find(op => op.isDefaultCancel && isValid(op, owner))
                : block.Default;
            // only loaded options (loadOptionsKey): pick like an NPC would - the default accept
            if (def == null)
            {
                NpcDecide(owner, block);
                return;
            }
            Execute(owner, def, true);
        }

        // load next but allow to be overwritten
        //scr_UpdateHandler.current.LoadEvent(false, nextEventID, nextEntryLabel);
    }
    /// <summary>
    /// EventEntry_Question.npcDecides: the NPC self picks a random enabled isDefaultAccept option (loaded options
    /// included) - an AP option only when it can be selected (CanSelectOption: performable, and not a sure refusal under
    /// deterministic rolls) - else the isDefaultCancel option; with neither, the event is terminated with an error log.
    /// </summary>
    static void NpcDecide(EventInstance owner, Event.EventEntry.EventEntry_Question block)
    {
        var all = ExpandOptions(owner, block);
        var accepts = all.FindAll(x => x.isDefaultAccept && !x.IsDisabled && CanSelectOption(owner, x));
        var pick = accepts.Count > 0 ? Utility.GetRandomElement(accepts) : all.Find(x => x.isDefaultCancel && !x.IsDisabled);
        if (pick == null)
        {
            if (block is Event.EventEntry.EventEntry_QuestionCommands commands)
                ContinueEmptyQuestion(owner, commands);
            else owner.Terminate($"npcDecides question {block.Name}: no default accept or default cancel option");
            return;
        }
        Execute(owner, pick, true);
    }

    public static void Execute(EventInstance owner, Event.EventEntry.EventEntry_InputField block)
    {

#if UNITY_EDITOR
        if (scr_System_CentralControl.current.LogPrefs.DLog_Events) Debug.Log($"Executing entry {block.question} isVisible {owner.isVisible}");
#endif

        if (owner.silent)
        {
            owner.Terminate($"silent run reached input field [{block.question}]");
            return;
        }

        if (owner.isVisible)
        {
            var snap = owner.CurrentUISpec.Overwrite(block.UISpec);
            block.UISpec.PersistInto(owner.CurrentUISpec);
            owner.QueueEventHeader();
            scr_UpdateHandler.current.AddEventCallback(() => scr_System_CampaignManager.current.AddLog_InputField(owner, block, false, snap));
            //scr_System_CampaignManager.current.AddLog_Question(owner, block, false);
            owner.Notify(EventStatus.waiting);
        }
        else
        {
            Debug.LogError($"Event {owner.Name} questionbox {block.Name} not visible to player! calling default cancel");
            var def = block.Default;
            if (def == null) return;
            Execute(owner, def, true);
        }

        // load next but allow to be overwritten
        //scr_UpdateHandler.current.LoadEvent(false, nextEventID, nextEntryLabel);
    }


    public static void Execute(EventInstance owner, Event.EventEntry.EventEntry_Branch block)
    {

#if UNITY_EDITOR
        if (scr_System_CentralControl.current.LogPrefs.DLog_Events) Debug.Log($"Executing branch ");
#endif
        bool executed = false;
        // in order: an AP option that cannot be selected (not performable, or a sure refusal under deterministic rolls)
        // counts as invalid, so the branch falls through to the next option. Branch APs are hardcoded procedures, so
        // ST/EN cost is optional (ignored in Validate, deducted when possible in ApplyCost).
        foreach (var p in block.options)
        {
            // Earlier matches can exhaust the shared budget. Fall through
            // before validation or narration when this round has no share.
            if (p.apSegmentLines != null && p.SegmentRange(owner).count == 0) continue;
            var isvalid = CanSelectOption(owner, p, optionalStatCost: true);
            if (!isvalid && p.RunsAP && isValid(p, owner))
            {
                // An earlier blocked alternative must not replace the running option's record.
                if (p.apSilent && owner.repeatingOption != null && owner.repeatingOption != p) continue;
                int interruptedSegment = owner.repeatingOption == p ? owner.nextSegment : 0;
                if (owner.repeatingOption == p) owner.InterruptAPReport();
                string blockReason = PreviewBlockReason(owner, p, optionalStatCost: true);
                if (p.apSilent && !owner.EntryResultsSilentActive)
                {
                    owner.BeginSilentAP(owner.CurrentEntryLabel ?? "", interruptedSegment);
                    try { LogBranchAPFailure(owner, p, blockReason); }
                    finally { owner.EndSilentAP(); }
                }
                else LogBranchAPFailure(owner, p, blockReason);
            }
            var executedd = isvalid && Execute(owner, p, sendNotify: false, optionalStatCost: true);
            if (executedd)
            {
                if (scr_System_CentralControl.current.LogPrefs.DLog_Events) Debug.Log($"Execute Branch {p.option} isvalid and executed");
                executed = true;

                break;
            }
            else
            {
                if (scr_System_CentralControl.current.LogPrefs.DLog_Events) Debug.Log($"Execute Branch {p.option} failed, isvalid? {isvalid} executed? {executedd} or execution error");
            }
        }

        if (executed) owner.Notify(EventStatus.running);
        else owner.Notify(EventStatus.reset);
    }

    /// <summary>
    /// The kojo ID an event kojo fetch looks up for self -> target: the AcceptanceMod overrideKojoEventID of a node with
    /// Requirement_KojoFetch naming kojoID (personality, active / locale member type, current activity - the holders a
    /// command's EvaluationPackage.ApplyPersonalityMods uses), else kojoID.
    /// </summary>
    static string ResolveKojoFetchID(Character_Trainable self, Character_Trainable target, string kojoID)
    {
        var personality = self?.Relationships?.Personality;
        if (personality == null || string.IsNullOrEmpty(kojoID)) return kojoID;
        var fm = self.FactionManager;
        var active = fm?.CurrentActiveMemberType;
        var locale = fm != null && fm.CurrentLocaleMemberType != active ? fm.CurrentLocaleMemberType : null;
        List<PersonalityAcceptanceMod> questMods = null;
        if (self.HasQuestOverride(QuestOverrideType.KojoFetch))
        {
            questMods = new List<PersonalityAcceptanceMod>();
            self.CollectQuestAcceptanceMods(questMods);
        }
        var overrideID = personality.FindKojoFetchOverride(self, target, kojoID, active?.AcceptanceMods, locale?.AcceptanceMods, fm?.CurrentActiveActivity?.AcceptanceMods, questMods);
        return overrideID == "" ? kojoID : overrideID;
    }

    /// <summary>
    /// Stores the GetKojoEntry executors' retrieved texts under AppendStrings[key]. storeMode: "" / "replace"
    /// (default) overwrites an existing key - the loop-back-to-menu pattern re-runs the fetch every pass, so
    /// Add would throw on the second pass; "append" adds to the existing list; "keep" leaves an existing
    /// value untouched. No-op on empty texts.
    /// </summary>
    static void StoreKojoAppendStrings(EventInstance owner, string key, List<string> texts, string storeMode)
    {
        if (texts.Count < 1) return;
        // tokens of AppendStrings already set when the kojo is fetched (e.g. GrantPermission's $permission_grant_type$
        // in a consent line): ParseEventEntry replaces AppendStrings in insertion order, so a token the fetched text
        // brings in after its own key was replaced would otherwise stay raw
        for (int i = 0; i < texts.Count; i++)
        {
            if (string.IsNullOrEmpty(texts[i]) || texts[i].IndexOf('$') < 0) continue;
            foreach (var kvp in owner.AppendStrings)
                if (kvp.Key != key && kvp.Value.Count > 0) texts[i] = texts[i].Replace($"${kvp.Key}$", String.Join(",", kvp.Value));
        }
        switch (storeMode)
        {
            case "append":
                if (owner.AppendStrings.TryGetValue(key, out var existing)) { existing.AddRange(texts); return; }
                break;
            case "keep":
                if (owner.AppendStrings.ContainsKey(key)) return;
                break;
        }
        owner.AppendStrings[key] = texts;
    }

    /// <summary>
    /// Resolves an executor scope key: "self" = owner.Self; "selfAndFollowers" = owner.Self plus the player's
    /// party members (only when owner.Self is the player - nobody else has followers); anything else =
    /// owner.Targets[key]. Returns false if the key is not resolvable.
    /// </summary>
    public static bool TryResolveExecTargets(EventInstance owner, string key, out List<Character_Trainable> result)
    {
        result = null;
        if (owner == null || key == null) return false;
        if (key == "self")
        {
            result = new List<Character_Trainable>() { owner.Self };
            return true;
        }
        if (key == "selfAndFollowers")
        {
            result = ResolveSelfAndFollowers(owner.Self);
            return true;
        }
        return owner.Targets.TryGetValue(key, out result);
    }

    /// <summary>
    /// GrantPermission / RevokePermission [granterKey, holderKey, permissionID, ...]: every distinct non-self directed
    /// granter → holder pair of the cross product. False (nothing to write) on empty keys, unresolved or null characters,
    /// no pair at all, or any pair the permission service rejects (unknown permission, dead / unregistered character) -
    /// checked for all pairs before the caller writes anything.
    /// </summary>
    static bool TryResolvePermissionPairs(EventInstance owner, Event.EventEntry.Executor exec,
        out List<KeyValuePair<Character_Trainable, Character_Trainable>> pairs)
    {
        pairs = new List<KeyValuePair<Character_Trainable, Character_Trainable>>();
        if (string.IsNullOrEmpty(exec.arguments[0]) || string.IsNullOrEmpty(exec.arguments[1]) || string.IsNullOrEmpty(exec.arguments[2])) return false;
        if (!TryResolveExecTargets(owner, exec.arguments[0], out var granters)
            || !TryResolveExecTargets(owner, exec.arguments[1], out var holders)
            || granters == null || holders == null || granters.Count == 0 || holders.Count == 0
            || granters.Any(c => c == null) || holders.Any(c => c == null))
        {
            Debug.LogWarning($"{exec.Type}: cannot resolve [{exec.arguments[0]}] → [{exec.arguments[1]}] (event {owner.CurrentEventID})");
            return false;
        }

        foreach (var granter in granters.GroupBy(c => c.RefID).Select(g => g.First()))
            foreach (var holder in holders.GroupBy(c => c.RefID).Select(g => g.First()))
            {
                if (granter.RefID == holder.RefID) continue;
                var query = PermissionService.Query(granter, holder, exec.arguments[2]);
                if (query.Error.Length != 0)
                {
                    Debug.LogWarning($"{exec.Type}: {granter.CallName} → {holder.CallName} [{exec.arguments[2]}] rejected: {query.Error} (event {owner.CurrentEventID})");
                    pairs.Clear();
                    return false;
                }
                pairs.Add(new KeyValuePair<Character_Trainable, Character_Trainable>(granter, holder));
            }
        return pairs.Count > 0;
    }

    /// <summary>
    /// Resolves a faction argument: "@selfHome" = the event self's home faction, "@selfActiveFaction" = its currently
    /// active faction, anything else = a faction ID.
    /// </summary>
    public static Manageable ResolveFactionArg(EventInstance owner, string arg)
    {
        if (string.IsNullOrEmpty(arg)) return null;
        if (arg == "@selfHome") return owner?.Self?.FactionManager.Faction_Home;
        if (arg == "@selfActiveFaction") return owner?.Self == null ? null : UtilityEX.GetActiveFactionFrom(new List<Character_Trainable>() { owner.Self })?.FactionOwnerRoot;
        return scr_System_CampaignManager.current.FindFactionByID(arg);
    }

    /// <summary>self plus the player's party members (only when self is the player - nobody else has followers).</summary>
    public static List<Character_Trainable> ResolveSelfAndFollowers(Character_Trainable self)
    {
        var result = new List<Character_Trainable>() { self };
        var cm = scr_System_CampaignManager.current;
        if (self != null && self == cm.Player)
        {
            foreach (var refID in cm.PlayerPartyMembers)
            {
                var follower = cm.FindInstanceByID(refID);
                if (follower != null && !result.Contains(follower)) result.Add(follower);
            }
        }
        return result;
    }

    /// <summary>
    /// Expands options with forEachTargetKey into one copy per character in owner.Targets[key] (see
    /// Options.forEachTargetKey); other options pass through unchanged, in order. If loadOptionsKey is given, the options
    /// stored under it (EventInstance.StoredOptions) come first, each with the question's loadOptionsResults appended.
    /// </summary>
    public static List<Event.EventEntry.Options> ExpandOptions(EventInstance owner, List<Event.EventEntry.Options> options, string loadOptionsKey = "", List<Event.EventEntry.Executor> loadOptionsResults = null, bool commandQuestion = false)
    {
        var result = new List<Event.EventEntry.Options>();
        if (owner != null && !string.IsNullOrEmpty(loadOptionsKey) && owner.StoredOptions.TryGetValue(loadOptionsKey, out var stored))
        {
            foreach (var op in stored)
            {
                if (op == null) continue;
                if (loadOptionsResults == null || loadOptionsResults.Count == 0) { result.Add(op); continue; }
                var copy = op.CloneForTarget(op.boundTarget);
                copy.Results = new List<Event.EventEntry.Executor>(op.Results);
                copy.Results.AddRange(loadOptionsResults);
                result.Add(copy);
            }
        }
        foreach (var op in options)
        {
            if (string.IsNullOrEmpty(op.forEachTargetKey))
            {
                if (!op.hideIfInvalid || isValid(op, owner)) result.Add(op);
                continue;
            }
            if (owner == null || !owner.Targets.TryGetValue(op.forEachTargetKey, out var charas)) continue;
            foreach (var chara in charas)
            {
                if (chara == null) continue;
                var copy = op.CloneForTarget(chara);
                if (!copy.hideIfInvalid || isValid(copy, owner)) result.Add(copy);
            }
        }

        // an option whose previewed acts cannot be performed, or (deterministic rolls) would be refused, stays visible but
        // disabled. A copy carries the reason - the authored option is shared and must not be changed.
        for (int i = 0; i < result.Count; i++)
        {
            var op = result[i];
            if (op == null || op.IsDisabled) continue;
            var reason = AppendedDisabledReason(owner, op);
            if (reason.Length == 0) reason = PreviewBlockReason(owner, op, bindCommandName: op.isCommand);
            if (reason.Length == 0) continue;
            var blocked = op.CloneForTarget(op.boundTarget);
            blocked.disabledReasonText = reason;
            result[i] = blocked;
        }
        if (owner != null && SleepSexUtility.RequiresPlayerChoice(owner))
        {
            result.RemoveAll(option => option.isDefaultCancel);
            if (!commandQuestion && !result.Exists(option => !option.IsDisabled && CanSelectOption(owner, option)))
            {
                string label = owner.CurrentEntryLabel;
                string next = label == "foreplay_sleep_q" || label == "foreplay_q" || label == "foreplay_limit_q"
                    ? "act_select"
                    : label != null && label.EndsWith("_no_enjoy_q", StringComparison.Ordinal)
                        ? "after_sex_outcome" : "return_to_caller";
                result.Add(new Event.EventEntry.Options
                {
                    option = "sleep_required_continue",
                    Results = new List<Event.EventEntry.Executor>
                    {
                        new Event.EventEntry.Executor
                        {
                            Type = Event.EventEntry.ExecutionType.JumpToLabel,
                            arguments = new List<string> { "", next }
                        }
                    }
                });
            }
        }
        return result;
    }

    /// <summary>Options.disabledReasonAppendKey's stored text (joined), or "" when unset / empty.</summary>
    static string AppendedDisabledReason(EventInstance owner, Event.EventEntry.Options op)
    {
        if (owner == null || string.IsNullOrEmpty(op.disabledReasonAppendKey)) return "";
        if (!owner.AppendStrings.TryGetValue(op.disabledReasonAppendKey, out var texts) || texts == null) return "";
        return string.Join("\n", texts).Trim('\n');
    }

    /// <summary>Display text of an option, with full/short name tokens resolved for per-target copies.</summary>
    public static string GetOptionText(EventInstance owner, Event.EventEntry.Options op)
    {
        if (op.isCommand && string.IsNullOrEmpty(op.option)) return op.commandName;
        var text = UtilityEX.ParseEventEntry(owner, op.option);
        if (op.isCommand) text = text.Replace("$command$", op.commandName);
        if (op.boundTarget != null)
            text = text.Replace("$name$", op.boundTarget.FullName)
                .Replace("$callname$", op.boundTarget.CallName)
                .Replace("$firstname$", op.boundTarget.FirstName);
        return text;
    }

    /// <summary>
    /// Tooltip lines for Options.apPreviews: each package is built and validated the way ExecuteAPOnSingleChara will run
    /// it (receiver's interaction job, stat cost ignored), then described like a command button (ui_ap_onHoverTooltip),
    /// plus the forced-acceptance note and the missing-permission consequence (CheckRelationshipChange: without
    /// permission, a Dislike attitude costs that side's trust) - or, per the preview's permission mode, what "grant" will
    /// grant and for how long (GrantMissingPermissions), or the "skip" note. Empty when the option has no previews.
    /// </summary>
    public static string BuildAPPreviewTooltip(EventInstance owner, Event.EventEntry.Options op)
    {
        if (owner == null || op == null) return "";
        var lines = new List<string>();
        AddPermissionPreviewLines(owner, op, lines);
        if (op.apPreviews == null || op.apPreviews.Count == 0) return string.Join("\n", lines);
        // orPrevious chains mirror a branch that tries its APs in order: only the first valid one is shown
        bool previousShownValid = false;
        for (int pi = 0; pi < op.apPreviews.Count; pi++)
        {
            var preview = op.apPreviews[pi];
            if (preview == null) continue;
            if (preview.orPrevious && previousShownValid) continue;
            previousShownValid = false;
            var ap = BuildPreviewPackage(owner, op, preview);
            if (ap == null) continue;
            string permissions = OptionAPPermissions(op, preview);
            bool grant = permissions == PermissionModeGrant;
            bool request = permissions == PermissionModeRequest;
            // as the run does: set before Validate so the shown rates carry no permission penalties
            ap.SkipPermissions = permissions == PermissionModeSkip;

            bool valid = ap.Validate();
            // an invalid act with an alternative after it: the branch just tries the next one
            bool hasAlternative = pi + 1 < op.apPreviews.Count && op.apPreviews[pi + 1] != null && op.apPreviews[pi + 1].orPrevious;
            if (!valid && hasAlternative) continue;

            if (lines.Count > 0) lines.Add("");
            lines.Add($"[{ap.DisplayName}]");
            if (!valid)
            {
                ap.tooltip.RemoveAll(x => string.IsNullOrEmpty(x));
                lines.Add(LocalizeDictionary.QueryThenParse("ui_event_apPreview_invalid"));
                if (ap.tooltip.Count > 0) lines.Add(string.Join("\n", ap.tooltip));
                continue;
            }
            previousShownValid = true;
            var rated = op.RunsAP ? RateOptionAP(owner, op, preview, ap) : ap;
            AddValidAPPreviewLines(ap, grant, request, preview.forceAccept, lines, rated);
            if (op.RunsAP) break;
        }
        return string.Join("\n", lines);
    }

    /// <summary>
    /// A validated package described like a command button (ui_ap_onHoverTooltip), plus its evaluation notes, the
    /// forced-acceptance note and the missing-permission consequence - or, when grant / request, what will be granted or
    /// asked (BuildAPPreviewTooltip, BuildJoinPreviewTooltip).
    /// </summary>
    static void AddValidAPPreviewLines(ActionPackage ap, bool grant, bool request, bool forceAccept, List<string> lines,
        ActionPackage rated = null)
    {
        var shown = rated ?? ap;
        lines.Add(shown.GetTooltips(LocalizeDictionary.QueryThenParse("ui_ap_onHoverTooltip")).Trim('\n'));
        // the evaluation's own notes (personality / membertype acceptance mods), as the forced-retry option lists them
        foreach (var note in shown.tooltip) if (!string.IsNullOrEmpty(note)) lines.Add(note);
        if (ap.AllowAutoUndress)
        {
            var autoUndressPreview = ap.AutoUndressPreview;
            if (!string.IsNullOrEmpty(autoUndressPreview)) lines.Add(autoUndressPreview);
        }
        if (forceAccept) lines.Add(LocalizeDictionary.QueryThenParse("ui_event_apPreview_forceAccept"));
        if (ap.SkipPermissions)
        {
            // no rules checked: nothing missing, nothing granted, no trust consequence
            lines.Add(LocalizeDictionary.QueryThenParse("ui_event_apPreview_skipPermission"));
            return;
        }

        // Validate() leaves ListEP unbuilt: evaluate the real EPs (no roll) to read their missing permissions
        foreach (var ep in ap.EvaluatePackagesWithoutRoll())
        {
            if (ep == null) continue;
            bool allGranted = true;
            foreach (var missing in ep.MissingPermissions)
            {
                if (missing == null || missing.Definition == null) continue;
                if (grant && CanGrantMissingPermission(missing))
                {
                    var type = PermissionService.ResolveGrantType(missing.Query, PermissionGrantSource.Event);
                    lines.Add(LocalizeDictionary.QueryThenParse("ui_event_apPreview_grantPermission")
                        .Replace("$permission$", LocalizeDictionary.QueryThenParse(missing.Definition.displayName))
                        .Replace("$granter$", missing.Granter.FirstName)
                        .Replace("$holder$", missing.Holder.FirstName)
                        .Replace("$type$", PermissionService.GrantTypeLabel(type)));
                    continue;
                }
                if (missing.Unaware) continue;
                if (request && missing.Granter != null && missing.Holder != null)
                {
                    // asked in the act's own request phase, decided as in the dialogue menu (no roll)
                    lines.Add(LocalizeDictionary.QueryThenParse("ui_event_apPreview_requestPermission")
                        .Replace("$permission$", LocalizeDictionary.QueryThenParse(missing.Definition.displayName))
                        .Replace("$granter$", missing.Granter.FirstName)
                        .Replace("$holder$", missing.Holder.FirstName));
                    lines.Add(PermissionService.RequestTooltip(missing.Granter, missing.Holder, missing.Query));
                    if (PermissionService.AcceptsRequest(missing.Granter, missing.Holder, missing.Query)
                        || PermissionService.AcceptsCoercedRequest(missing.Granter, missing.Holder, missing.Query)) continue;
                    allGranted = false;
                    continue;
                }
                allGranted = false;
                lines.Add(LocalizeDictionary.QueryThenParse("ui_event_apPreview_missingPermission")
                    .Replace("$permission$", LocalizeDictionary.QueryThenParse(missing.Definition.displayName))
                    .Replace("$granter$", missing.Granter == null ? "-" : missing.Granter.FirstName)
                    .Replace("$holder$", missing.Holder == null ? "-" : missing.Holder.FirstName));
            }
            // every missing permission is granted (on pick, or by an accepted request): the act runs with permission,
            // no trust consequence (unless the COM's legacy permissionBonus list also cleared hasPermission - not granted here)
            bool legacyBonus = ep.targetCOM?.AcceptanceCheck != null && ep.targetCOM.AcceptanceCheck.permissionBonus.Count > 0;
            if (ep.hasPermission || ((grant || request) && allGranted && !legacyBonus)) continue;
            // CheckRelationshipChange runs for each side; the player has no attitude roll worth showing
            if (ep.Receiver != null && ep.Receiver != ep.Doer && ep.Receiver.RefID != 0 && ep.Doer != null)
                lines.Add(PreviewTrustLossLine(ep.Receiver, ep.Doer, ep.AttitudeRateNegReceiver));
            if (ep.Doer != null && ep.Doer.RefID != 0 && ep.Receiver != null && ep.Receiver != ep.Doer)
                lines.Add(PreviewTrustLossLine(ep.Doer, ep.Receiver, ep.AttitudeRateNegDoer));
        }
    }

    /// <summary>
    /// Choice label for joining a privacy action (ExecutionType.SetJoinablePrivacyActionName): when the joiner joins
    /// as a receiver and the joined variant defines COM_Variant.joinDisplayName, use that joiner-side label with
    /// $target$/$targetname$ substituted from the first doer (matching scr_panel_COMmanager). Otherwise fall back to
    /// the variant's DisplayName and substitute $target$/$targetname$ if present.
    /// </summary>
    public static string FormatJoinablePrivacyActionName(ActionPackage joined, Character_Trainable joiner, Character_Trainable fallbackOwner = null)
    {
        if (joined == null || joined.targetCOM == null) return "";
        bool joinedAsReceiver = joiner != null && !joined.DoerRefs.Contains(joiner.RefID) && joined.ReceiverRefs.Contains(joiner.RefID);
        var doerTarget = (joined.doer != null && joined.doer.Count > 0 && joined.doer[0] != null) ? joined.doer[0] : fallbackOwner;
        if (joinedAsReceiver && joined.targetCOM.variants != null
            && joined.COMVariantID >= 0 && joined.COMVariantID < joined.targetCOM.variants.Count)
        {
            string joinKey = joined.targetCOM.variants[joined.COMVariantID].joinDisplayName;
            if (!string.IsNullOrEmpty(joinKey))
            {
                string joinText = LocalizeDictionary.QueryThenParse(joinKey);
                if (doerTarget != null)
                    joinText = joinText.Replace("$target$", doerTarget.FirstName).Replace("$targetname$", doerTarget.FirstName);
                return joinText;
            }
        }

        string text = joined.targetCOM.DisplayName(joined.COMVariantID);
        if (text.Contains("$target$") || text.Contains("$targetname$"))
        {
            Character_Trainable target = joinedAsReceiver
                ? doerTarget
                : ((joined.receiver != null && joined.receiver.Count > 0 && joined.receiver[0] != null)
                    ? joined.receiver[0]
                    : doerTarget);
            if (target != null)
                text = text.Replace("$target$", target.FirstName).Replace("$targetname$", target.FirstName);
        }
        return text;
    }

    /// <summary>
    /// Hover tooltip of joining source: joined = the validated copy with the joiner added (RequestLeaveUtility.
    /// TryGetJoinablePrivacyAction), described like a command button. Joining rolls the package's own request
    /// (ActionPackage.JoinAP, no forced response), so missing permissions show as asked in its request phase.<br/>
    /// blockReason: with deterministic rolls, the join's check rate (JoinCheckRate) below DeterministicThreshold refuses it
    /// for sure - the option is shown disabled (ui_event_apPreview_deterministicBlocked, as PreviewBlockReason). Else "".
    /// </summary>
    public static string BuildJoinPreviewTooltip(ActionPackage source, ActionPackage joined, out string blockReason)
    {
        blockReason = "";
        if (source == null || joined == null) return "";
        var lines = new List<string>();
        AddValidAPPreviewLines(joined, false, true, false, lines);

        var campaign = scr_System_CampaignManager.current;
        if (campaign != null && campaign.DeterministicRolls)
        {
            int rate = JoinCheckRate(source, joined);
            if (rate < 100 && rate < campaign.DeterministicThreshold)
                blockReason = LocalizeDictionary.QueryThenParse("ui_event_apPreview_deterministicBlocked")
                    .Replace("$rate$", $"{rate}%")
                    .Replace("$threshold$", $"{campaign.DeterministicThreshold}%");
        }
        return string.Join("\n", lines);
    }

    /// <summary>
    /// PreviewCheckRate for a join: the joined package's (validated copy of source with the joiner added) proposal (doers)
    /// and acceptance (receivers) rates, minus the player's own side, which is never refused. The join runs its request
    /// phase, so when every missing permission would be granted (PermissionService.AcceptsRequest) the rate is read with
    /// them held (re-validated with permissions skipped). Under deterministic rolls, at or above DeterministicThreshold the
    /// join is sure to pass (EvaluationPackage.RollRequest / RollResponse).
    /// </summary>
    static int JoinCheckRate(ActionPackage source, ActionPackage joined)
    {
        var doers = new List<int>(joined.DoerRefs);
        var receivers = new List<int>(joined.ReceiverRefs);
        var rated = joined;
        bool anyMissing = false, allAccepted = true;
        foreach (var ep in joined.EvaluatePackagesWithoutRoll())
        {
            if (ep == null) continue;
            foreach (var missing in ep.MissingPermissions)
            {
                if (missing == null || missing.Unaware || missing.Definition == null) continue;
                anyMissing = true;
                if (!PermissionService.AcceptsRequest(missing.Granter, missing.Holder, missing.Query)
                    && !PermissionService.AcceptsCoercedRequest(missing.Granter, missing.Holder, missing.Query)) allAccepted = false;
            }
        }
        if (anyMissing && allAccepted)
        {
            var granted = source.Copy();
            granted.ResetRequest(doers, receivers, source.masterRef);
            granted.SkipPermissions = true;
            if (granted.Validate()) rated = granted;
        }

        int playerRef = scr_System_CampaignManager.current.Player.RefID;
        int rate = 100;
        bool playerOnlyDoer = doers.Count == 1 && doers[0] == playerRef;
        if (!playerOnlyDoer) rate = Math.Min(rate, rated.RequestRate);
        bool anyNPCReceiver = false;
        foreach (var r in receivers) if (r != playerRef && !doers.Contains(r)) { anyNPCReceiver = true; break; }
        if (anyNPCReceiver) rate = Math.Min(rate, rated.ResponseRate);
        return rate;
    }

    /// <summary>
    /// Options.permissionPreviews: "already held", else the request decision as the dialogue menu explains it
    /// (PermissionService.RequestTooltip: pass/fail - requests are decided by the relationship, no roll - unmet
    /// requirements and the lifetime a grant would get).
    /// </summary>
    static void AddPermissionPreviewLines(EventInstance owner, Event.EventEntry.Options op, List<string> lines)
    {
        if (op.permissionPreviews == null) return;
        foreach (var preview in op.permissionPreviews)
        {
            if (preview == null || string.IsNullOrEmpty(preview.permission)) continue;
            var granter = ResolvePreviewActor(owner, op, preview.granter);
            var holder = ResolvePreviewActor(owner, op, preview.holder);
            if (granter == null || holder == null) continue;
            var query = PermissionService.Query(granter, holder, preview.permission);
            var name = query?.Definition == null ? preview.permission : LocalizeDictionary.QueryThenParse(query.Definition.displayName);

            if (lines.Count > 0) lines.Add("");
            if (query != null && query.Error.Length == 0 && query.HasPermission)
            {
                lines.Add(LocalizeDictionary.QueryThenParse("ui_event_permissionPreview_held")
                    .Replace("$granter$", granter.FirstName).Replace("$holder$", holder.FirstName).Replace("$permission$", name));
                continue;
            }
            lines.Add(LocalizeDictionary.QueryThenParse("ui_event_permissionPreview_request")
                .Replace("$granter$", granter.FirstName).Replace("$holder$", holder.FirstName).Replace("$permission$", name));
            lines.Add(PermissionService.RequestTooltip(granter, holder, query));
        }
    }

    /// <summary>
    /// The preview's package, built the way ExecuteAPOnSingleChara runs it (receiver's interaction job, stat cost
    /// ignored), not yet validated. Null when an actor / COM / job is missing or the receiver fails receiver_conditions
    /// (the act will not run).
    /// </summary>
    internal static ActionPackage BuildPreviewPackage(EventInstance owner, Event.EventEntry.Options op, EventAPPreview preview, bool optionalStatCost = false)
    {
        if (preview == null) return null;
        var doer = ResolvePreviewActor(owner, op, preview.doer);
        var receiver = ResolvePreviewActor(owner, op, preview.receiver);
        if (doer == null) return null;
        if (op.RunsAP && !string.IsNullOrEmpty(preview.receiver) && preview.receiver != "none"
            && (receiver == null || receiver == doer)) return null;
        if (receiver != null)
            foreach (var cond in preview.receiver_conditions)
                if (!isValid(cond, owner, receiver)) return null;

        string id = ResolveCommandID(owner, preview);
        if (string.IsNullOrEmpty(id)) return null;
        var com = scr_System_Serializer.current?.MasterList?.COMs?.GetByID(id);
        if (com != null && SleepSexUtility.IsRequiredPlayerSkip(owner) && com.comTags.Contains("initSex")) return null;
        var job = receiver == null ? doer.InteractionJob : receiver.InteractionJob;
        if (com == null || job == null || job.ParentRoom == null) return null;
        int requesterRef = op.RunsAP ? PreviewRequesterRef(owner, op, preview) : -1;
        var ap = com.MakePackage(job, new List<int>() { doer.RefID }, receiver == null ? new List<int>() : new List<int>() { receiver.RefID }, requesterRef);
        if (ap != null)
        {
            ap.IgnoreStatCost = !op.RunsAP || preview.ignoreStatCost;
            ap.OptionalStatCost = optionalStatCost && !ap.IgnoreStatCost;
            ap.SkipPermissions = OptionAPPermissions(op, preview) == PermissionModeSkip;
            ap.AllowAutoUndress = preview.autoUndress;
            ap.IgnoreRequireExisting = preview.ignoreRequireExisting || (!string.IsNullOrEmpty(preview.comKey)
                && GetFirstAppendString(owner, preview.comKey + "_direct") == id);
            ApplyEventInjectedTags(ap, preview.doerTags, preview.receiverTags, preview.comTags, preview.firstExpKojoID, preview.preventFirstExperience);
            // Validate the option as ExecuteAPOnSingleChara will run it: a duel's projected pair acts from different rooms.
            if (op.RunsAP && IsDuelEvent(owner)) ConfigureEventRequest(owner, ap, preview.forceAccept);
        }
        return ap;
    }

    /// <summary>EventAPPreview.requester: "" = the event self, "none" = nobody (-1), else the target key's single character</summary>
    static int PreviewRequesterRef(EventInstance owner, Event.EventEntry.Options op, EventAPPreview preview)
    {
        if (string.IsNullOrEmpty(preview.requester)) return owner.Self?.RefID ?? -1;
        return ResolvePreviewActor(owner, op, preview.requester)?.RefID ?? -1;
    }

    static string OptionAPPermissions(Event.EventEntry.Options op, EventAPPreview preview) =>
        op.RunsAP && (string.IsNullOrEmpty(preview.permissions) || preview.permissions == "none")
            ? PermissionModeRequest : preview.permissions;

    /// <summary>A low-consciousness granter (Unaware) is never granted for - same rule as RequestMissingPermissions.</summary>
    static bool CanGrantMissingPermission(MissingPermission missing)
    {
        return missing != null && !missing.Unaware && missing.Definition != null && missing.Granter != null && missing.Holder != null;
    }

    /// <summary>
    /// Why an option's previewed acts make it unselectable (disabled reason text), or "" when they don't:
    /// - none of its acts can be performed (every built preview fails Validate - orPrevious alternatives included): the
    ///   option would do nothing; the reason lists the first act's validation messages;
    /// - deterministic rolls (scr_System_CampaignManager.DeterministicRolls): an acceptance check passes only at a rate of
    ///   at least DeterministicThreshold (EvaluationPackage.RollRequest / RollResponse; 100 always passes), so an act that
    ///   would run below it is refused. Force-accepted acts never block.
    /// Previews whose actors / receiver_conditions rule them out (BuildPreviewPackage null) are not counted.
    /// </summary>
    static string DoerStaminaBlockReason(EventInstance owner, Event.EventEntry.Options op, EventAPPreview preview)
    {
        if (preview == null || preview.minDoerStaminaPercent <= 0f) return "";
        var doer = ResolvePreviewActor(owner, op, preview.doer);
        if (doer?.Stats?.Stamina == null) return "";
        float pct = doer.Stats.Stamina.ValuePercentile;
        if (pct + 1e-4f >= preview.minDoerStaminaPercent) return "";
        return LocalizeDictionary.QueryThenParse("ui_ap_CharaReqUtility_missingCost")
            .Replace("$name$", doer.FirstName)
            .Replace("$stat$", doer.Stats.Stamina.DisplayName)
            .Replace("$requirement$", $"{Mathf.RoundToInt(preview.minDoerStaminaPercent * 100f)}%")
            .Replace("$amount$", $"{Mathf.RoundToInt(pct * 100f)}%");
    }

    static string PreviewBlockReason(EventInstance owner, Event.EventEntry.Options op, bool optionalStatCost = false, bool bindCommandName = false)
    {
        using var duelTiming = EraDuelTiming.Measure(EraDuelTiming.Phase.Preview);
        if (op == null) return "";
        if (op.apPreviews == null || op.apPreviews.Count == 0)
            return op.RunsAP ? LocalizeDictionary.QueryThenParse("ui_event_apPreview_invalidBlocked") : "";
        var campaign = scr_System_CampaignManager.current;
        bool deterministic = campaign != null && campaign.DeterministicRolls;
        int built = 0, runnable = 0;
        int lowestRate = 100;
        bool refused = false;
        List<string> firstInvalidReasons = null;
        bool previousShownValid = false;
        for (int pi = 0; pi < op.apPreviews.Count; pi++)
        {
            var preview = op.apPreviews[pi];
            if (preview == null) continue;
            if (preview.orPrevious && previousShownValid) continue;
            previousShownValid = false;
            var ap = BuildPreviewPackage(owner, op, preview, optionalStatCost);
            if (ap == null) continue;
            built++;
            string staminaReason = (!optionalStatCost && !ap.IgnoreStatCost) ? DoerStaminaBlockReason(owner, op, preview) : "";
            bool valid = ap.Validate();
            if (bindCommandName)
            {
                // Validation chooses the solo or paired variant. Upgrade labels may be shared by
                // several parents, so keep the parent in the answer and in later narration.
                var parent = op.selectedCOM.UpgradeParent;
                op.commandName = parent == null ? ap.DisplayName : LocalizeDictionary.QueryThenParse("qc_variant")
                    .Replace("$base$", parent.DisplayName()).Replace("$variant$", ap.DisplayName);
            }
            if (!valid || staminaReason.Length > 0)
            {
                if (firstInvalidReasons == null)
                {
                    firstInvalidReasons = new List<string>() { $"[{ap.DisplayName}]" };
                    foreach (var line in ap.tooltip) if (!string.IsNullOrEmpty(line)) firstInvalidReasons.Add(line);
                    if (staminaReason.Length > 0) firstInvalidReasons.Add(staminaReason);
                }
                continue;
            }
            previousShownValid = true;
            runnable++;
            if (!deterministic || preview.forceAccept)
            {
                if (op.RunsAP) break;
                continue;
            }

            int rate = PreviewCheckRate(owner, op, preview, ap, optionalStatCost);
            if (rate < 100 && rate < campaign.DeterministicThreshold)
            {
                refused = true;
                lowestRate = Math.Min(lowestRate, rate);
            }
            if (op.RunsAP) break;
        }

        if ((built > 0 || op.RunsAP) && runnable == 0)
        {
            var reason = LocalizeDictionary.QueryThenParse("ui_event_apPreview_invalidBlocked");
            return firstInvalidReasons == null ? reason : reason + "\n" + string.Join("\n", firstInvalidReasons);
        }
        if (refused)
            return LocalizeDictionary.QueryThenParse("ui_event_apPreview_deterministicBlocked")
                .Replace("$rate$", $"{lowestRate}%")
                .Replace("$threshold$", $"{campaign.DeterministicThreshold}%");
        return "";
    }

    /// <summary>
    /// The rate the act's acceptance checks are decided on: the doer's proposal and the receiver's acceptance - minus the
    /// player's own side, which is never refused. In "request" mode, when every missing permission would be granted
    /// (PermissionService.AcceptsRequest), the act is judged with them held: re-evaluated with permissions skipped.
    /// </summary>
    static int PreviewCheckRate(EventInstance owner, Event.EventEntry.Options op, EventAPPreview preview, ActionPackage ap, bool optionalStatCost = false)
    {
        var rated = op.RunsAP ? RateOptionAP(owner, op, preview, ap, optionalStatCost) : ap;
        string permissions = OptionAPPermissions(op, preview);
        if (!op.RunsAP && permissions == PermissionModeRequest)
        {
            bool anyMissing = false, allAccepted = true;
            foreach (var ep in ap.EvaluatePackagesWithoutRoll())
            {
                if (ep == null) continue;
                foreach (var missing in ep.MissingPermissions)
                {
                    if (missing == null || missing.Unaware || missing.Definition == null) continue;
                    anyMissing = true;
                    if (!PermissionService.AcceptsRequest(missing.Granter, missing.Holder, missing.Query)
                    && !PermissionService.AcceptsCoercedRequest(missing.Granter, missing.Holder, missing.Query)) allAccepted = false;
                }
            }
            if (anyMissing && allAccepted)
            {
                var granted = BuildPreviewPackage(owner, op, preview, optionalStatCost);
                if (granted != null)
                {
                    granted.SkipPermissions = true;
                    if (granted.Validate()) rated = granted;
                }
            }
        }

        var player = scr_System_CampaignManager.current.Player;
        var doer = ResolvePreviewActor(owner, op, preview.doer);
        var receiver = ResolvePreviewActor(owner, op, preview.receiver);
        int rate = 100;
        if (doer != player) rate = Math.Min(rate, rated.RequestRate);
        if (receiver != null && receiver != doer && receiver != player) rate = Math.Min(rate, rated.ResponseRate);
        return rate;
    }

    static ActionPackage RateOptionAP(EventInstance owner, Event.EventEntry.Options op, EventAPPreview preview, ActionPackage ap, bool optionalStatCost = false)
    {
        if (ap.MachineControlledDoer) return ap;
        string permissions = OptionAPPermissions(op, preview);
        if (permissions != PermissionModeRequest && permissions != PermissionModeGrant) return ap;
        var rated = BuildPreviewPackage(owner, op, preview, optionalStatCost);
        if (rated == null) return ap;
        rated.PreviewPermissionGrants = permissions == PermissionModeGrant ? PermissionGrantSource.Event : PermissionGrantSource.Request;
        return rated.Validate() ? rated : ap;
    }

    /// <summary>
    /// ExecuteAPOnSingleChara permission mode "grant": grants every permission the validated package is missing
    /// (PermissionGrantSource.Event) before it runs. PermissionService.ResolveGrantType keeps the relationship's say:
    /// Normal when the pair meets the definition's prerequisites and normal-grant tags, else today's Temporary.
    /// Each new grant prints ui_event_permissionGranted - logged directly, so it shows even inside an
    /// EntryResultsSilent batch that hides the AP's own output.
    /// </summary>
    static void GrantMissingPermissions(EventInstance owner, ActionPackage ap, MessageCollect target = null)
    {
        // Validate() leaves ListEP unbuilt: evaluate the real EPs (no roll) to read their missing permissions
        foreach (var ep in ap.EvaluatePackagesWithoutRoll())
        {
            if (ep == null) continue;
            foreach (var missing in ep.MissingPermissions)
            {
                if (!CanGrantMissingPermission(missing)) continue;
                var type = PermissionService.ResolveGrantType(missing.Query, PermissionGrantSource.Event);
                if (!PermissionService.TryGrant(missing.Granter, missing.Holder, missing.Definition.ID, PermissionGrantSource.Event, out var changed)
                    || !changed) continue;
                LogPermissionGrant(owner, missing, type, target);
            }
        }
    }

    internal static void LogPermissionGrant(EventInstance owner, MissingPermission permission, PermissionGrantType type,
        MessageCollect target = null, bool after = false)
    {
        var message = LocalizeDictionary.QueryThenParse("ui_event_permissionGranted")
            .Replace("$granter$", permission.Granter.FirstName)
            .Replace("$holder$", permission.Holder.FirstName)
            .Replace("$permission$", LocalizeDictionary.QueryThenParse(permission.Definition.displayName))
            .Replace("$type$", PermissionService.GrantTypeLabel(type));
        LogEventSystemLine(owner, message, target, after);
    }

    internal static void LogMissingPermission(EventInstance owner, MissingPermission permission, MessageCollect target = null)
    {
        var message = LocalizeDictionary.QueryThenParse("ui_event_apPreview_missingPermission")
            .Replace("$granter$", permission.Granter.FirstName)
            .Replace("$holder$", permission.Holder.FirstName)
            .Replace("$permission$", LocalizeDictionary.QueryThenParse(permission.Definition.displayName));
        LogEventSystemLine(owner, message, target, after: false);
    }

    /// <summary>A room-visible system line queued in event order (RevealFaction's path); silent runs: the log entry's tooltip.
    /// When target is supplied, adds to that MessageCollect so it flushes in chronological order with the AP's checks and kojo.</summary>
    static void LogEventSystemLine(EventInstance owner, string message, MessageCollect target = null, bool after = false)
    {
        if (owner == null || string.IsNullOrEmpty(message)) return;
        if (target != null)
        {
            var descTarget = new DescriptionCollector(message, owner.Self == null || owner.Self.CurrentRoom == null ? VisibilityLevel.Global : VisibilityLevel.Roomwide);
            if (after) target.AddMessage_After(descTarget, owner.Self?.CurrentRoom);
            else target.AddMessage_Before(descTarget, owner.isVisible || owner.silent, owner.Self?.CurrentRoom);
            return;
        }
        if (owner.silent) { owner.SilentSink?.AddTooltip(message); return; }
        var desc = new DescriptionCollector(message, owner.Self == null || owner.Self.CurrentRoom == null ? VisibilityLevel.Global : VisibilityLevel.Roomwide);
        if (owner.Self != null && owner.Self.CurrentRoom != null) owner.Self.CurrentRoom.NotifyDescCollect(desc, MessageCollect_Type.after);
        var snap = owner.CurrentUISpec.Clone();
        scr_UpdateHandler.current.AddEventCallback(() => scr_System_CampaignManager.current.AddLog(desc, owner.Self, false, null, snap, owner.playerDuel));
    }

    static string PreviewTrustLossLine(Character_Trainable loser, Character_Trainable toward, int dislikeRate)
    {
        return LocalizeDictionary.QueryThenParse("ui_event_apPreview_trustLoss")
            .Replace("$name$", loser.FirstName)
            .Replace("$target$", toward.FirstName)
            .Replace("$rate$", $"{dislikeRate}%");
    }

    /// <summary>Preview actor key: the option's bindTargetKey is its bound character; otherwise "self" or a single bound target.</summary>
    internal static Character_Trainable ResolvePreviewActor(EventInstance owner, Event.EventEntry.Options op, string key)
    {
        if (string.IsNullOrEmpty(key) || key == "none") return null;
        if (op.boundTarget != null && key == op.bindTargetKey) return op.boundTarget;
        if (!TryResolveExecTargets(owner, key, out var list) || list == null || list.Count != 1) return null;
        return list[0];
    }

    public static bool Execute(EventInstance owner, Event.EventEntry.Options ops, bool sendNotify = false, bool optionalStatCost = false)
    {
        bool success = false;
        try
        {
            success = ExecuteOption(owner, ops, sendNotify, optionalStatCost);
            return success;
        }
        catch
        {
            if (owner.EntryResultsReuseDepth == 0) owner.Terminate("exception while executing option");
            throw;
        }
        finally
        {
            // Executor conditions and onSelect can fail without passing through Execute(Executor).
            if (!success && owner.EntryResultsReuseDepth == 0) owner.EndEntryResultsSilent(true);
        }
    }

    public static bool CanSelectOption(EventInstance owner, Event.EventEntry.Options op, bool optionalStatCost = false) =>
        isValid(op, owner) && (!op.RunsAP || PreviewBlockReason(owner, op, optionalStatCost).Length == 0);

    static string FormatAPFailureLine(string line) =>
        LocalizeDictionary.HasKey("event_apFailureLine")
            ? LocalizeDictionary.QueryThenParse("event_apFailureLine").Replace("$content$", line)
            : line;

    static void LogBranchAPFailure(EventInstance owner, Event.EventEntry.Options op, string reason)
    {
        var preview = op?.apPreviews?.FirstOrDefault(p => p != null);
        string comName = preview == null ? "<unknown>" : ResolveCommandID(owner, preview);
        if (!string.IsNullOrEmpty(comName))
        {
            var com = scr_System_Serializer.current?.MasterList?.COMs?.GetByID(comName);
            if (com != null) comName = com.DisplayName();
        }
        var doer = preview != null ? ResolvePreviewActor(owner, op, preview.doer) : null;
        var receiver = preview != null ? ResolvePreviewActor(owner, op, preview.receiver) : null;
        string doerName = doer?.FirstName ?? (string.IsNullOrEmpty(preview?.doer) ? "<unknown>" : preview.doer);
        bool isSolo = preview == null || string.IsNullOrEmpty(preview.receiver) || preview.receiver == "none";
        string receiverName = receiver?.FirstName ?? preview?.receiver ?? "";
        string actors = isSolo ? doerName : $"{doerName} -> {receiverName}";
        string cleanReason = string.IsNullOrWhiteSpace(reason) ? "" : reason.Replace("\r", "").Replace("\n", " | ").Trim();
        string line = string.IsNullOrEmpty(cleanReason)
            ? $"Command {comName} ({actors}) failed to execute."
            : $"Command {comName} ({actors}) failed to execute: {cleanReason}";

        Debug.LogWarning($"[Event {owner.CurrentEventID} / {owner.CurrentEntryLabel ?? "<none>"}] {line}");
        if (owner.EntryResultsSilentActive) return;

        string dimLine = FormatAPFailureLine(line);
        var desc = new DescriptionCollector(dimLine, owner.RelevantActors);
        desc.message_excludeRelated = dimLine;
        owner.message.AddMessage_After(desc, owner.Self?.CurrentRoom);
        if (owner.CapturingAP) return;
        if (owner.silent)
        {
            owner.SilentSink?.Capture(owner.message);
        }
        else
        {
            owner.FlushAPExperienceBatch();
            owner.message.FinalizeEXP(owner.RelevantActors, out var expDesc);
            if (expDesc != null)
            {
                if (owner.Self?.CurrentRoom != null) owner.Self.CurrentRoom.NotifyDescCollect(expDesc, MessageCollect_Type.exp);
                owner.message.messages_exp.Add(expDesc);
            }
            owner.FlushCollectLogsWithExperience(owner.message, owner.Self, owner.CurrentUISpec.Clone());
        }
    }

    static bool ExecuteOption(EventInstance owner, Event.EventEntry.Options ops, bool sendNotify, bool optionalStatCost = false)
    {
        if (owner.repeatingOption != null && owner.repeatingOption != ops) owner.InterruptAPReport();
        if (ops.RunsAP && sendNotify && !CanSelectOption(owner, ops, optionalStatCost)) return false;
        if (ops.isCommand) StoreCommand(owner, ops);
        if (ops.boundTarget != null && !string.IsNullOrEmpty(ops.bindTargetKey))
            owner.Targets[ops.bindTargetKey] = new List<Character_Trainable>() { ops.boundTarget };

        using (owner.EntryResultsSilentActive ? MessageCollect.SuppressPresentation(owner.message) : null)
            ops.onSelect?.Invoke(owner);

        var range = ops.RunsAP ? ops.SegmentRange(owner) : default;
        int segments = range.count;
        int segment = owner.repeatingOption == ops ? owner.nextSegment : 0;
        if (segment > 0) owner.BeginEntryChoices();
        owner.repeatingOption = null;
        owner.nextSegment = 0;
        string line = segments > 0 ? ops.apSegmentLines[range.start + segment] : ops.line;
        EventLineSnapshot parsed = null;
        UISpec snap = null;
        if (!owner.EntryResultsSilentActive && owner.isVisible && !string.IsNullOrEmpty(line))
        {
            bool rA = !owner.isPlayerRelated;

            // snapshot before this option's own Results run, so a SetBGImage attached here only affects entries printed after it
            snap = owner.CurrentUISpec.Overwrite(ops.UISpec);
            // sticky fields (e.g. bgImagePath) this option overrides become the new running default for entries after it
            ops.UISpec.PersistInto(owner.CurrentUISpec);

            // text resolved after Results (parsed, below), not at display time - see Execute(EventEntry_Line)
            owner.QueueEventHeader(line);
            scr_UpdateHandler.current.AddEventCallback(() => scr_System_CampaignManager.current.AddLog_Line(owner, ops, rA, false, snap, parsed));
        }

        // allow next to be overridden by any of results
        bool continue_notify = true;
        foreach (var op in ops.Results)
        {
            if (op.isValid()) continue_notify = Execute(owner, op) && continue_notify;
            else continue_notify = false;
        }
        // The AP outcome schedules the next entry. A question or branch can be active with no next entry queued.
        if (ops.commandSelectionOnly && continue_notify && owner.Active)
        {
            owner.LoadNext(label: ops.apSuccessLabel);
        }
        else if (ops.RunsAP && continue_notify && owner.Active)
        {
            if (segments > 0 && !owner.EntryResultsSilentActive && owner.silent && !string.IsNullOrEmpty(line))
                owner.SilentSink?.AddLine(UtilityEX.ParseEventEntry(owner, line));
            bool retain = ops.apSilent && !owner.EntryResultsSilentActive;
            if (retain) owner.BeginSilentAP(owner.CurrentEntryLabel ?? "", segment);
            bool performed;
            string failureReason;
            try
            {
                owner.BeginAPReport(ops, segments);
                performed = ExecuteOptionAP(owner, ops, optionalStatCost, out failureReason);
                if (owner.apReport?.Batch == true && performed && segment + 1 < segments)
                    owner.FlushAPSegment(); // Milestones stay at the segment that earned them.
                else
                    owner.FinishAPReport(segments > 0);
                if (!performed && optionalStatCost) LogBranchAPFailure(owner, ops, failureReason);
            }
            catch
            {
                owner.InterruptAPReport();
                throw;
            }
            finally
            {
                if (retain) owner.EndSilentAP();
            }
            var label = performed ? ops.apSuccessLabel : ops.apFailureLabel;
            if (performed && segment + 1 < segments)
            {
                owner.repeatingOption = ops;
                owner.nextSegment = segment + 1;
                label = owner.CurrentEntryLabel;
            }
            if (string.IsNullOrEmpty(label)) continue_notify = false;
            else owner.LoadNext(label: label);
        }

        if (snap != null) parsed = EventLineSnapshot.Take(owner, line, ops.tooltip, snap);

        if (segments == 0 && !owner.EntryResultsSilentActive && owner.silent && ops.line != "") owner.SilentSink?.AddLine(UtilityEX.ParseEventEntry(owner, ops.line));
        if (continue_notify && owner.canRun)
        {
            if (sendNotify) owner.Notify(EventStatus.running, true);
            return true;
        }
        else
        {
            if (sendNotify) owner.Notify(EventStatus.reset);
            return false;
        }
        //scr_UpdateHandler.current.NotifyEventStatus(EventStatus.running, false, true);
    }

    static bool ExecuteOptionAP(EventInstance owner, Event.EventEntry.Options option, bool optionalStatCost, out string failureReason)
    {
        failureReason = "";
        if (option.apPreviews == null) return false;
        foreach (var config in option.apPreviews)
        {
            var ap = BuildPreviewPackage(owner, option, config, optionalStatCost);
            if (ap == null || !ap.Validate()) continue;
            if (!optionalStatCost && !ap.IgnoreStatCost && DoerStaminaBlockReason(owner, option, config).Length > 0) continue;
            bool untilClimax = !string.IsNullOrEmpty(config.requiredClimax);
            int repeat = config.repeat;
            if (!string.IsNullOrEmpty(config.repeatKey) &&
                (!owner.AppendStrings.TryGetValue(config.repeatKey, out var counts) || counts.Count != 1 ||
                 !int.TryParse(counts[0], out repeat) || repeat < 1))
            {
                failureReason = "Invalid AP repeat count for " + config.repeatKey;
                return false;
            }
            string resolvedObjName = string.IsNullOrEmpty(config.objectName)
                ? ""
                : LocalizeDictionary.QueryThenParse(UtilityEX.ParseEventEntry(owner, config.objectName));
            string resolvedComId = ResolveCommandID(owner, config);
            if (scr_System_Serializer.current?.GetByNameOrID_COM(resolvedComId) is COM_SexPackage pkg
                && pkg.subCommands != null && pkg.subCommands.Count > 0)
            {
                bool anyOk = false;
                List<string> subFailures = null;
                int subRepeat = Math.Max(repeat, pkg.minRepeatPerSubCommand);
                if (pkg.requireDoerClimax) subRepeat = Math.Max(subRepeat, 60);
                string subReqClimax = untilClimax ? config.requiredClimax : (pkg.requireDoerClimax ? config.doer : null);
                bool subUntilClimax = !string.IsNullOrEmpty(subReqClimax);
                int segmentCount = option.apSegmentLines?.Length ?? 0;
                for (int s = 0; s < pkg.subCommands.Count; s++)
                {
                    string subId = pkg.subCommands[s];
                    if (string.IsNullOrEmpty(subId)) continue;
                    if (s > 0)
                    {
                        owner.FinishAPReport(segmentCount > 0);
                        owner.BeginAPReport(option, segmentCount);
                        if (pkg.clearClimaxDebuffBetweenSteps)
                        {
                            if (TryResolveExecTargets(owner, config.doer, out var dList) && dList != null)
                                for (int di = 0; di < dList.Count; di++) COM_SexPackage.ClearPostClimaxDebuff(dList[di]);
                            if (!string.IsNullOrEmpty(config.receiver) && config.receiver != "none"
                                && TryResolveExecTargets(owner, config.receiver, out var rList) && rList != null)
                                for (int ri = 0; ri < rList.Count; ri++) COM_SexPackage.ClearPostClimaxDebuff(rList[ri]);
                        }
                    }
                    var subExec = new Event.EventEntry.Executor
                    {
                        Type = subUntilClimax ? Event.EventEntry.ExecutionType.ExecuteSexAPOnSingleCharaTillClimax
                            : Event.EventEntry.ExecutionType.ExecuteAPOnSingleChara,
                        arguments = new List<string> { config.doer, config.receiver, subId, subRepeat.ToString() },
                        stopAtFirstClimax = !subUntilClimax,
                        allowLimitWithoutClimax = pkg.requireDoerClimax,
                        birthVolume = config.volume,
                        birthObjectName = resolvedObjName,
                        injectedDoerTags = config.doerTags,
                        injectedReceiverTags = config.receiverTags,
                        injectedCOMTags = config.comTags,
                        firstExpKojoID = config.firstExpKojoID,
                        preventFirstExperience = config.preventFirstExperience
                    };
                    if (subUntilClimax) subExec.arguments.Add(subReqClimax);
                    subExec.arguments.Add(config.ignoreStatCost.ToString());
                    subExec.arguments.Add(config.forceAccept.ToString());
                    subExec.arguments.Add(OptionAPPermissions(option, config));
                    string subCaptured = "";
                    bool subOk = ExecuteAPOnSingleChara(owner, subExec, resolveInEvent: true, requesterRefOverride: PreviewRequesterRef(owner, option, config), optionalStatCost: optionalStatCost, onFailure: r => subCaptured = r, autoUndress: config.autoUndress, ignoreRequireExisting: ap.IgnoreRequireExisting, allowUpgrade: config.allowUpgrade);
                    if (subOk) anyOk = true;
                    else if (!string.IsNullOrEmpty(subCaptured))
                        (subFailures ??= new List<string>()).Add(subId + ": " + subCaptured);
                }
                failureReason = anyOk || subFailures == null ? "" : string.Join("; ", subFailures);
                return anyOk;
            }
            var exec = new Event.EventEntry.Executor
            {
                Type = untilClimax ? Event.EventEntry.ExecutionType.ExecuteSexAPOnSingleCharaTillClimax
                    : Event.EventEntry.ExecutionType.ExecuteAPOnSingleChara,
                arguments = new List<string> { config.doer, config.receiver, resolvedComId, repeat.ToString() },
                stopAtFirstClimax = option.apSegmentLines != null,
                birthVolume = config.volume,
                birthObjectName = resolvedObjName,
                injectedDoerTags = config.doerTags,
                injectedReceiverTags = config.receiverTags,
                injectedCOMTags = config.comTags,
                firstExpKojoID = config.firstExpKojoID,
                preventFirstExperience = config.preventFirstExperience
            };
            if (untilClimax) exec.arguments.Add(config.requiredClimax);
            exec.arguments.Add(config.ignoreStatCost.ToString());
            exec.arguments.Add(config.forceAccept.ToString());
            exec.arguments.Add(OptionAPPermissions(option, config));
            string captured = "";
            bool ok = ExecuteAPOnSingleChara(owner, exec, resolveInEvent: true, requesterRefOverride: PreviewRequesterRef(owner, option, config), optionalStatCost: optionalStatCost, onFailure: r => captured = r, autoUndress: config.autoUndress, ignoreRequireExisting: ap.IgnoreRequireExisting, allowUpgrade: config.allowUpgrade);
            failureReason = captured;
            return ok;
        }
        failureReason = "no valid preview package";
        return false;
    }

    /// <summary>
    /// Value argument of SetSelfKojoVariable/ModSelfKojoVariable. A literal int is used as-is (every pre-existing
    /// call). Otherwise the argument is treated as an int passed through as a string - a $token$ resolved by
    /// Utility.ParseEventEntry (e.g. "$amountValue$" from FireObligationEvent, "$victim.refID$") - then parsed.
    /// Token keys must match ParseEventEntry's [a-zA-Z._] keyword regex (no digits), and a multi-target refkey
    /// joins with "," and so fails to parse. Failure writes nothing and logs, so a typo'd token is visible
    /// instead of silently storing a wrong number.
    /// </summary>
    static bool TryResolveKojoValueArgument(EventInstance owner, Event.EventEntry.Executor exec, string arg, out int value)
    {
        if (int.TryParse(arg, out value)) return true;
        if (string.IsNullOrEmpty(arg) || !arg.Contains("$"))
        {
            Debug.LogWarning($"{exec.Type}: value argument [{arg}] is neither an int nor a $token$ (event {owner.CurrentEventID}, variable {(exec.arguments.Count > 2 ? exec.arguments[2] : "")})");
            return false;
        }

        var resolved = UtilityEX.ParseEventEntry(owner, arg);
        if (int.TryParse(resolved, out value)) return true;
        Debug.LogWarning($"{exec.Type}: value argument [{arg}] resolved to [{resolved}], not an int - nothing written (event {owner.CurrentEventID}, variable {(exec.arguments.Count > 2 ? exec.arguments[2] : "")})");
        return false;
    }

    const int MaxEntryResultsReuseDepth = 32;
    const int MaxEntryResultsReuseNodes = 10000;

    sealed class ReusedEntryResult
    {
        public Event.EventEntry.Executor executor;
        public List<ReusedEntryResult> nested;
        public string source;
    }

    static bool TryBuildEntryResults(EventInstance owner, Event context, Event.EventEntry.Executor reference,
        HashSet<List<Event.EventEntry.Executor>> path, int depth, ref int budget, out List<ReusedEntryResult> built)
    {
        built = null;
        if (depth > MaxEntryResultsReuseDepth || reference.arguments == null
            || reference.arguments.Count < 2 || reference.arguments.Count > 3
            || string.IsNullOrEmpty(reference.arguments[1])) return false;
        var eventID = reference.arguments[0];
        var definition = string.IsNullOrEmpty(eventID) || eventID == context?.ID ? context
            : owner.ResolveEntryResultsEvent(eventID);
        if (definition?.events == null) return false;
        var entries = definition.events.Where(e => e != null && e.label == reference.arguments[1]).ToList();
        if (entries.Count != 1) return false;
        var optionID = reference.arguments.Count == 3 ? reference.arguments[2] : "";
        List<Event.EventEntry.Executor> results;
        if (entries[0] is Event.EventEntry.EventEntry_Line line && string.IsNullOrEmpty(optionID)) results = line.Results;
        else if (entries[0] is Event.EventEntry.EventEntry_Branch branch && !string.IsNullOrEmpty(optionID))
        {
            var options = branch.options?.Where(o => o != null && o.option == optionID).ToList();
            if (options == null || options.Count != 1) return false;
            results = options[0].Results;
        }
        else return false;
        if (results == null || !path.Add(results)) return false;
        try
        {
            built = new List<ReusedEntryResult>();
            foreach (var result in results)
            {
                if (--budget < 0 || result == null) return false;
                if (result.Type == Event.EventEntry.ExecutionType.JumpToLabel) continue;
                // A referenced node cannot independently close or replace the caller's batch.
                if (result.Type == Event.EventEntry.ExecutionType.BeginEntryResultsSilent
                    || result.Type == Event.EventEntry.ExecutionType.EndEntryResultsSilent
                    || result.Type == Event.EventEntry.ExecutionType.BeginAPExperienceBatch
                    || result.Type == Event.EventEntry.ExecutionType.EndAPExperienceBatch) return false;
                var node = new ReusedEntryResult { executor = result,
                    source = $"event={definition.ID}, label={entries[0].label}, option={optionID}" };
                if (result.Type == Event.EventEntry.ExecutionType.ExecuteEntryResultsSilent
                    && !TryBuildEntryResults(owner, definition, result, path, depth + 1, ref budget, out node.nested)) return false;
                built.Add(node);
            }
            return true;
        }
        finally { path.Remove(results); }
    }

    static bool ExecuteReusedEntryResults(EventInstance owner, List<ReusedEntryResult> results)
    {
        bool success = true;
        foreach (var result in results)
        {
            var previousSource = owner.EntryResultsSource;
            owner.EntryResultsSource = result.source;
            try
            {
                if (!result.executor.isValid()) success = false;
                else success = (result.nested != null ? ExecuteReusedEntryResults(owner, result.nested)
                    : Execute(owner, result.executor)) && success;
            }
            finally { owner.EntryResultsSource = previousSource; }
        }
        return success;
    }

    public static bool ExecuteEntryResultsSilent(EventInstance owner, Event.EventEntry.Executor reference)
    {
        bool success = false;
        bool implicitBatch = !owner.EntryResultsSilentActive;
        try
        {
            int budget = MaxEntryResultsReuseNodes;
            if (owner.EntryResultsReuseDepth >= MaxEntryResultsReuseDepth
                || !TryBuildEntryResults(owner, owner.ResolveEntryResultsEvent(""), reference,
                    new HashSet<List<Event.EventEntry.Executor>>(), 1, ref budget, out var results)) return false;
            if (implicitBatch) owner.BeginEntryResultsSilent();
            owner.EntryResultsReuseDepth++;
            try
            {
                using (MessageCollect.SuppressPresentation(owner.message)) success = ExecuteReusedEntryResults(owner, results);
                return success;
            }
            finally { owner.EntryResultsReuseDepth--; }
        }
        finally
        {
            if ((implicitBatch || !success) && owner.EntryResultsReuseDepth == 0) owner.EndEntryResultsSilent(true);
        }
    }

    static void DisruptSleepForEvent(Character_Trainable actor, EventInstance owner, bool discardOutput)
    {
        if (!discardOutput)
        {
            actor.DisruptSleep(owner);
            return;
        }
        var previousMessage = owner.message;
        var preparationMessage = new MessageCollect(true, false);
        owner.message = preparationMessage;
        try
        {
            using (MessageCollect.SuppressPresentation(preparationMessage)) actor.DisruptSleep(owner);
        }
        finally
        {
            owner.message = previousMessage;
            preparationMessage.Clear();
        }
    }

    /// <summary>ExecuteAPOnSingleChara / EventAPPreview permission modes (default "none": normal permission rules).</summary>
    public const string PermissionModeGrant = "grant", PermissionModeSkip = "skip", PermissionModeRequest = "request";
    static bool UsesCommandNarration(string eventID) =>
        eventID == "simplified_sex" || eventID == SleepSexUtility.EventID_NightAssaultSex;

    internal static void LogCommandBegin(string eventID, ActionPackage ap, MessageCollect output)
    {
        if (ap.requestAccepted && UsesCommandNarration(eventID)) ap.LogMessage_Begin(output);
    }

    internal static void LogCommandEnd(ActionPackage ap, MessageCollect output, bool finalRound, bool climaxed)
    {
        if (ap.executeSuccessful && (finalRound || climaxed)) ap.LogMessage_After(output);
    }

    /// <summary> ExecuteAPOnSingleChara output: kojo + EXP (default) / kojo only (EXP still granted, not shown) / kojo + EXP + the DC result line </summary>
    public const string OutputModeFull = "full", OutputModeKojoOnly = "kojoOnly", OutputModeWithCheck = "withCheck";

    static MessageCollectSections ParseMessageCollectSections(List<string> args)
    {
        var mask = MessageCollectSections.None;
        foreach (var raw in args)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            switch (raw.Trim().ToLowerInvariant())
            {
                case "all": mask |= MessageCollectSections.All; break;
                case "ac":
                case "checks": mask |= MessageCollectSections.Checks; break;
                case "dc":
                case "results":
                case "complete": mask |= MessageCollectSections.Results; break;
                case "before":
                case "begin": mask |= MessageCollectSections.Before; break;
                case "kojo": mask |= MessageCollectSections.Kojo; break;
                case "exp": mask |= MessageCollectSections.Exp; break;
                case "kojo_after":
                case "kojoafter": mask |= MessageCollectSections.KojoAfter; break;
                case "after": mask |= MessageCollectSections.After; break;
                case "movement": mask |= MessageCollectSections.Movement; break;
            }
        }
        return mask;
    }

    /// <summary>
    /// ExecutionType.RollCommandDC: an event's own roll of a command's DC (Difficulty.noAutoRoll), with the bonus of a solo
    /// package's roll (ActionPackage.CollectPairMods, no receiver) and its natural 1 / 20 rule (ActionPackage.Execution).
    /// </summary>
    static bool RollCommandDC(EventInstance owner, Event.EventEntry.Executor exec)
    {
        if (exec.arguments.Count < 3 || string.IsNullOrEmpty(exec.arguments[2])) return false;
        if (!TryResolveExecTargets(owner, exec.arguments[0], out var actors) || actors == null) return false;
        Character_Trainable actor = null;
        foreach (var c in actors) if (c != null) { actor = c; break; }
        if (actor == null) return false;
        var com = scr_System_Serializer.current.MasterList.COMs.GetByID(exec.arguments[1]);
        if (com == null || com.baseD20Check <= 0) return false;

        var dcMods = new EvaluationPackage.Modifiers();
        var tags = new List<string>(com.comTags);
        Utility.DistinctInPlace(tags);
        int bonus = actor.Skills.GetRelevantSkills(null, tags, dcMods);
        foreach (var skillID in com.DifficultyCheck.SkillBonus_Doer)
        {
            var skill = actor.GetSkill(skillID);
            if (skill == null) continue;
            int level = skill.GetSkillLevel;
            if (level <= 0) continue;
            bonus += level;
            dcMods.AddModifier(actor.RefID, skill.DisplayName, level);
        }
        bonus += com.GetClothingFitMod(actor, dcMods);

        int baseDC = com.baseD20Check;
        int diceRoll = Utility.Dice(1, 20);
        Memory_Response result;
        if (diceRoll >= 20) result = Memory_Response.CriticalSuccess;
        else if (diceRoll <= 1) result = Memory_Response.CriticalFailure;
        else result = diceRoll + bonus >= baseDC ? Memory_Response.Success : Memory_Response.Failure;

        var mods = dcMods.GetAllModifiers();
        string storeKey = exec.arguments[2];
        owner.AppendStrings[storeKey] = new List<string>() { result.ToString() };
        owner.AppendStrings[storeKey + "_text"] = new List<string>() {
            $"{com.DisplayName(-1)} ({actor.FirstName}) D20 = {diceRoll}{(mods.Count > 0 ? $" + {bonus}" : "")} = {diceRoll + bonus} {(result >= Memory_Response.Success ? ">=" : "<")} {baseDC}, {LocalizeDictionary.QueryThenParse($"Memory_Response_{result}")}" };
        owner.AppendStrings[storeKey + "_tooltip"] = new List<string>() { String.Join("\n", mods) };
        return true;
    }

    static bool IsDuelEvent(EventInstance owner) =>
        owner.CurrentEventID == EraDuelEvents.EventId || owner.CurrentEventTrigger == EventTrigger.OnDuelEffect;

    static void ApplyEventInjectedTags(ActionPackage ap, List<string> doerTags, List<string> receiverTags, List<string> comTags, string firstExpKojoID = null, bool preventFirstExperience = false)
    {
        if (ap == null) return;
        if (doerTags != null && doerTags.Count > 0) ap.EventInjectedDoerTags = new List<string>(doerTags);
        if (receiverTags != null && receiverTags.Count > 0) ap.EventInjectedReceiverTags = new List<string>(receiverTags);
        if (comTags != null && comTags.Count > 0) ap.EventInjectedCOMTags = new List<string>(comTags);
        if (!string.IsNullOrEmpty(firstExpKojoID)) ap.FirstExpKojoID = firstExpKojoID;
        if (preventFirstExperience) ap.PreventFirstExperience = true;
    }

    static void ConfigureEventRequest(EventInstance owner, ActionPackage ap, bool forceAccept)
    {
        bool duel = IsDuelEvent(owner);
        if (duel)
        {
            ap.SourceEvent = owner; // Needed for remote pair validation before injection.
            ap.CorruptedDuelActorRefs = owner.corruptedDuelActorRefs;
        }
        bool duelSex = duel && ap is ActionPackage_Sex;
        ap.ForceAccept = duelSex || forceAccept;
        ap.IgnoreCoverage = duelSex || EquipmentEventUtility.IsEquipEvent(owner);
        if (!duelSex) return;
        // The activating seat is independent of both the source actor and the scripted requester.
        if (owner.CurrentEventTrigger == EventTrigger.OnDuelEffect &&
            owner.Targets.TryGetValue("duelOwner", out var owners) && owners?.Count == 1 && owners[0] != null)
            ap.SetDuelMaster(owners[0]);
        if (ap.targetCOM is COM_MadMachine machine && machine.Hypnotized)
            ap.ConfigureMachineControl(false);
        else if (owner.CurrentEventID == "EraDuel_39907_restore" && ap.targetCOM?.ID == "com_sex_P_cowgirl")
            ap.ConfigureMachineControl(true);
    }

    /// <param name="requesterRefOverride">option APs: the requester EventAPPreview.requester resolved to (else event self / -1)</param>
    static bool ExecuteAPOnSingleChara(EventInstance owner, Event.EventEntry.Executor exec, bool resolveInEvent = false, int? requesterRefOverride = null, bool optionalStatCost = false, Action<string> onFailure = null, bool autoUndress = false, bool ignoreRequireExisting = false, bool allowUpgrade = false)
    {
        using var duelTiming = EraDuelTiming.Measure(EraDuelTiming.Phase.APSetup);
        bool duel = IsDuelEvent(owner);
        if (duel) resolveInEvent = true;
        bool untilClimax = exec.Type == Event.EventEntry.ExecutionType.ExecuteSexAPOnSingleCharaTillClimax;
        List<Character_Trainable> doers = null, receivers = null;
        var required = new List<Character_Trainable>();
        var completed = new HashSet<Character_Trainable>();
        Dictionary<Character_Trainable, float> checkpoints = null;
        int attempted = 0, injected = 0, completedIterations = 0;
        int maxIteration = 1;
        bool ignoreStatCost = false;
        bool forceAccept = false;
        string permissionMode = "none";
        string outputMode = OutputModeFull;
        string resolvedComId = null;

        string Refs(IEnumerable<Character_Trainable> actors, int argument = -1)
        {
            // Preflight may stop before resolution. Only inspect already-bound targets here, never resolve scopes.
            if (actors == null && argument >= 0 && exec.arguments != null && exec.arguments.Count > argument
                && exec.arguments[argument] != null && owner.Targets.TryGetValue(exec.arguments[argument], out var bound)) actors = bound;
            return actors == null ? "unresolved" : string.Join(",", actors.Select(c => c == null ? "null" : c.RefID.ToString()));
        }

        bool Fail(string reason, bool physiology = false)
        {
            string state = "";
            if (physiology && checkpoints != null)
            {
                // Debug stat queries only (stored / already-cached state): Severity/MaxValue and readiness getters can evaluate
                // modifiers, populate caches or consume RNG. Raw values are deliberately distinguished from the checkpoint.
                const string unavailable = "unavailable";
                string F(float value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);
                var sb = new System.Text.StringBuilder("; physiology=[");
                var logged = new HashSet<Character_Trainable>();
                void AppendActor(Character_Trainable actor)
                {
                    if (actor == null || !logged.Add(actor)) return;
                    if (logged.Count > 1) sb.Append("; ");
                    var stats = actor.Debug_StoredStats;
                    var stimulation = stats?.GetStatusEXByStringMatch("chara_status_sex_stimulation");
                    sb.Append("ref=").Append(actor.RefID)
                        .Append(", checkpoint=").Append(checkpoints.TryGetValue(actor, out var checkpoint) ? F(checkpoint) : "not required")
                        .Append(", stimulationCurrent=").Append(stimulation != null && stimulation.Debug_TryGetCachedSeverity(out var current) ? F(current) : unavailable)
                        .Append(", stimulationCurrentRaw=").Append(stimulation != null ? F(stimulation.StoredSeverity) : unavailable)
                        .Append(", ST=").Append(stats != null && stats.Debug_TryGetStatbarValue("stats_derived_extended_stamina", out var st) ? F(st) : unavailable)
                        .Append(", HP=").Append(stats != null && stats.Debug_TryGetStatbarValue("stats_derived_extended_hp", out var hp) ? F(hp) : unavailable)
                        .Append(", climaxBlocker=").Append(actor.Body == null ? "" : actor.Body.isClimaxing().ToString())
                        .Append(", climaxingRaw=[");
                    stats?.Debug_AppendStoredStatusSeverities("chara_status_climaxing", sb);
                    sb.Append("], aftermathRaw=[");
                    stats?.Debug_AppendStoredStatusSeverities("chara_status_sexual_climax_after", sb);
                    sb.Append(']');
                }
                if (doers != null) for (int i = 0; i < doers.Count; i++) AppendActor(doers[i]);
                if (receivers != null) for (int i = 0; i < receivers.Count; i++) AppendActor(receivers[i]);
                state = sb.Append(']').ToString();
            }
            owner.duelDebug?.Invoke(reason);
            string comArg = resolvedComId ?? (exec.arguments != null && exec.arguments.Count > 2 ? exec.arguments[2] : "<missing>");
            Debug.LogWarning($"Event AP failed: event={owner.CurrentEventID}, entry={owner.CurrentEntryLabel ?? "<none>"}, "
                + $"source=[{owner.EntryResultsSource ?? "direct"}], executor={exec.Type}, COM={comArg}, "
                + $"args=[{(exec.arguments == null ? "null" : string.Join(", ", exec.arguments))}], doers=[{Refs(doers, 0)}], receivers=[{Refs(receivers, 1)}], "
                + $"required=[{Refs(required)}], completedActors=[{Refs(completed)}], attemptedIteration={attempted}, completedIterations={completedIterations}, injected={injected}, limit={maxIteration}, ignoreStatCost={ignoreStatCost}, forceAccept={forceAccept}, permissions={permissionMode}; reason={reason}{state}");
            if (duel)
            {
                string cardId = owner.AppendStrings.TryGetValue("duelCardId", out var cids) && cids.Count > 0 ? cids[0] : "";
                string trig = owner.AppendStrings.TryGetValue("duelTrigger", out var trs) && trs.Count > 0 ? trs[0] : "";
                string doerName = doers != null && doers.Count > 0 && doers[0] != null ? doers[0].FirstName : Refs(doers, 0);
                string recvName = receivers != null && receivers.Count > 0 && receivers[0] != null ? receivers[0].FirstName : Refs(receivers, 1);
                string actors = string.IsNullOrEmpty(recvName) || recvName == "unresolved" ? doerName : $"{doerName} -> {recvName}";
                string ctx = string.IsNullOrEmpty(cardId)
                    ? $"event={owner.CurrentEventID}"
                    : $"event={owner.CurrentEventID}, card={cardId}{(string.IsNullOrEmpty(trig) ? "" : ":" + trig)}";
                string notice = reason == "missing COM"
                    ? $"[Unimplemented Duel AP] {comArg} ({actors}) [{ctx}]"
                    : $"[Duel AP Fallback] {comArg} ({actors}) failed: {reason} [{ctx}]";
                notice = FormatAPFailureLine(notice);
                owner.ReportAPNotice(notice);
                if (!owner.EntryResultsSilentActive && owner.message != null)
                {
                    var desc = new DescriptionCollector(notice, owner.RelevantActors);
                    desc.message_excludeRelated = notice;
                    owner.message.AddMessage_After(desc, owner.Self?.CurrentRoom);
                }
            }
            onFailure?.Invoke(reason);
            return false;
        }

        if (exec.arguments == null || exec.arguments.Count < (untilClimax ? 5 : 3)) return Fail("missing arguments");
        bool isSolo = string.IsNullOrEmpty(exec.arguments[1]) || exec.arguments[1] == "none";
        owner.AppendStrings[exec.arguments[0] + "_climaxed"] = new List<string>() { "false" };
        if (!isSolo) owner.AppendStrings[exec.arguments[1] + "_climaxed"] = new List<string>() { "false" };
        if (exec.arguments.Count >= 4 && (!int.TryParse(exec.arguments[3], out maxIteration) || maxIteration < 1)) return Fail("invalid repeat/iteration count");
        int flagIndex = untilClimax ? 5 : 4;
        if (exec.arguments.Count > flagIndex && !bool.TryParse(exec.arguments[flagIndex], out ignoreStatCost))
            return Fail("invalid ignoreStatCost boolean");
        if (exec.arguments.Count > flagIndex + 1 && !bool.TryParse(exec.arguments[flagIndex + 1], out forceAccept))
            return Fail("invalid forceAccept boolean");
        if (exec.arguments.Count > flagIndex + 2 && !string.IsNullOrEmpty(exec.arguments[flagIndex + 2]))
        {
            permissionMode = exec.arguments[flagIndex + 2];
            if (permissionMode != "none" && permissionMode != PermissionModeGrant && permissionMode != PermissionModeSkip
                && permissionMode != PermissionModeRequest)
                return Fail("invalid permission mode (none / grant / skip / request)");
        }
        if (exec.arguments.Count > flagIndex + 3 && !string.IsNullOrEmpty(exec.arguments[flagIndex + 3]))
        {
            outputMode = exec.arguments[flagIndex + 3];
            if (outputMode != OutputModeFull && outputMode != OutputModeKojoOnly && outputMode != OutputModeWithCheck)
                return Fail("invalid output mode (full / kojoOnly / withCheck)");
        }
        bool showExp = outputMode != OutputModeKojoOnly;
        bool showCheck = outputMode == OutputModeWithCheck;
        if (!TryResolveExecTargets(owner, exec.arguments[0], out doers) || doers == null)
            return Fail("unresolved doer targets");
        if (isSolo)
        {
            receivers = new List<Character_Trainable>();
        }
        else if (!TryResolveExecTargets(owner, exec.arguments[1], out receivers) || receivers == null)
            return Fail("unresolved receiver targets");
        if (untilClimax)
        {
            if (!TryResolveExecTargets(owner, exec.arguments[4], out required) || required == null)
                return Fail("unresolved required climax targets");
            if (required.Count == 0) return Fail("empty required climax targets");
            if (required.Any(c => c == null)) return Fail("null required climax actor");
        }

        if (isSolo)
        {
            if (doers.Count != 1 || doers[0] == null) return Fail("invalid solo pairing: expected non-null singleton doer");
        }
        else
        {
            if (doers.Count != 1 || doers[0] == null || receivers.Count != 1 || receivers[0] == null
                || doers[0] == receivers[0]) return Fail("invalid pairing: expected distinct non-null singleton doer and receiver");
        }
        var receiver = isSolo ? null : receivers[0];
        var participants = doers.Concat(receivers).Distinct().ToList();
        required = required.Distinct().ToList();
        if (required.Any(c => !participants.Contains(c))) return Fail("required actor outside pair");

        var job = isSolo ? doers[0].InteractionJob : receiver.InteractionJob;
        string comID = exec.arguments[2];
        if (!string.IsNullOrEmpty(comID) && comID.Length > 2 && comID[0] == '$' && comID[comID.Length - 1] == '$'
            && owner.AppendStrings.TryGetValue(comID.Substring(1, comID.Length - 2), out var resolvedComIDs) && resolvedComIDs.Count > 0)
            comID = resolvedComIDs[0];
        // tokens inside an ID (a fit event's com_toy_lick_$equipmentItemID$): each from AppendStrings
        if (!string.IsNullOrEmpty(comID) && comID.IndexOf('$') >= 0)
            foreach (var kvp in owner.AppendStrings)
                if (kvp.Value.Count > 0) comID = comID.Replace($"${kvp.Key}$", kvp.Value[0]);
        resolvedComId = comID;
        var com = scr_System_Serializer.current?.MasterList?.COMs?.GetByID(comID);
        if (com == null) return Fail("missing COM");
        if (job == null) return Fail("missing interaction job");
        if (job.ParentRoom == null) return Fail("missing job room");
        bool sceneEntry = com.comTags.Contains("initSex");
        if (sceneEntry && SleepSexUtility.IsRequiredPlayerSkip(owner)) return Fail("bedtime event does not allow sex scene entry");
        bool isDevicePulse = owner.Parameters.ContainsKey(EquipmentEventUtility.VibrationLevelParam);
        bool isItemSex = com.ActionPackageClass == "ActionPackage_ItemSex";
        bool isEquipEvent = owner.Parameters.ContainsKey(EquipmentEventUtility.ItemParam);
        // a device fit's insertion act reads like a played act: its begin narration, seen as the player sees acts
        // (the completion line is left out - the begin line already says it)
        bool isFitEvent = EquipmentEventUtility.IsEquipEvent(owner);
        bool skipJobSwap = duel || sceneEntry || isDevicePulse || isItemSex || isEquipEvent;

        var campaign = scr_System_CampaignManager.current;
        var collector = owner.EntryResultsSilentActive ? owner.message
            : new MessageCollect(true) { accumulateExperience = true, PlayerDuel = owner.playerDuel };
        // kojoOnly: this call's EXP is granted but neither shown nor fed to a batch / the event's EXP summary
        if (!owner.EntryResultsSilentActive) collector.exp.numericSink = showExp && !owner.CapturingAP ? owner.APExperienceBatch : null;
        if (showExp || owner.EntryResultsSilentActive) owner.TrackExperience(collector.exp);
        var participantRefs = participants.Select(c => c.RefID).ToList();
        var doerRefs = doers.Select(c => c.RefID).ToList();
        int requesterRef = requesterRefOverride ?? (resolveInEvent ? owner.Self?.RefID ?? -1 : -1);
        var previousJobs = doers.ToDictionary(c => c, c => c.CurrentJob);
        checkpoints = required.ToDictionary(c => c, c => c.Stats.SexStimulation?.UnclampedSeverity ?? 0f);
        var previousFamily = owner.SilentFamily;

        // the result kojo of the last package run (repeats / until-climax iterations replace it): added to the collector
        // before the single selective flush in finally, which prints checks -> before -> kojo -> exp -> kojo_after -> after
        var report = resolveInEvent ? owner.apReport : null;
        bool narrateCommand = resolveInEvent && !owner.EntryResultsSilentActive && UsesCommandNarration(owner.CurrentEventID);
        List<KojoCollector> lastKojo = null;
        DescriptionCollector lastCheck = null;
        bool succeeded = false;

        void Flush(MessageCollectSections keep)
        {
            if (owner.EntryResultsSilentActive) return;
            collector.FilterSections(keep);
            if ((keep & MessageCollectSections.Exp) != 0)
            {
                collector.FinalizeEXP(participantRefs, out var desc);
                if (desc != null)
                {
                    collector.messages_exp.Add(desc);
                    job.ParentRoom.NotifyDescCollect(desc, MessageCollect_Type.exp);
                }
            }
            if (!collector.exp.HasNonNumericMessages && collector.MessageCount == 0) return;
            // silent: everything collected (EXP, climax kojo, first-experience line + kojo) goes into the log entry's tooltip
            if (owner.silent) owner.SilentSink?.Capture(collector);
            // a fit act's lines from the player's side, like any act the player watches (the NPC's own side is its kojo only)
            else owner.FlushCollectLogsWithExperience(collector, isFitEvent ? campaign.Player : owner.Self, owner.CurrentUISpec.Clone());
        }

        try
        {
            if (owner.silent && owner.SilentFamily == null) owner.SilentFamily = new ExpeditionSilentRunner.ExecutionFamily();
            foreach (var doer in doers)
            {
                if (!skipJobSwap) doer.ChangeCurrentJob(job);
                // The receiver's interaction job supplies AP context only. A duel never relocates participants.
                if (!duel && (!skipJobSwap || campaign.Map.FindRoomByChara(doer.RefID)?.RefID != job.ParentRoom.RefID))
                    campaign.MoveCharacterTo(doer, job.ParentRoom);
            }

            for (int iteration = 0; iteration < maxIteration; iteration++)
            {
                using var roundTiming = EraDuelTiming.Measure(EraDuelTiming.Phase.Round);
                attempted = iteration + 1;
                bool firstEventRound = resolveInEvent && iteration == 0;
                COM iterCom = com;
                bool iterIgnoreRequireExisting = ignoreRequireExisting;
                if (allowUpgrade && com.HasUpgrades)
                {
                    int pickIdx = UnityEngine.Random.Range(0, 1 + com.upgrades.Count);
                    if (pickIdx > 0)
                    {
                        var candidate = com.upgrades[pickIdx - 1];
                        if (candidate != null)
                        {
                            iterCom = candidate;
                            iterIgnoreRequireExisting = true;
                        }
                    }
                }
                var ap = iterCom.MakePackage(job, doerRefs, isSolo ? new List<int>() : new List<int>() { receiver.RefID }, requesterRef);
                if (ap == null && iterCom != com)
                {
                    iterCom = com;
                    iterIgnoreRequireExisting = ignoreRequireExisting;
                    ap = com.MakePackage(job, doerRefs, isSolo ? new List<int>() : new List<int>() { receiver.RefID }, requesterRef);
                }
                if (ap == null) return Fail("package null", untilClimax);
                if (untilClimax && !(ap is ActionPackage_Sex)) return Fail($"package wrong type: {ap.GetType().Name}; expected ActionPackage_Sex", true);
                ap.IgnoreStatCost = ignoreStatCost;
                // Direct procedural executors (resolveInEvent == false), branch option APs (optionalStatCost == true),
                // and follow-up iterations (iteration > 0) treat ST/EN as optional: skip Validate affordability check,
                // still deduct whatever ST/EN is available in ApplyCost.
                ap.OptionalStatCost = !ignoreStatCost && (!resolveInEvent || optionalStatCost || iteration > 0);
                bool acceptRound = forceAccept || (resolveInEvent && iteration > 0);
                // set before Validate: every evaluation of this package (validation, ForceExecute1, execution) skips the rules
                ap.SkipPermissions = permissionMode == PermissionModeSkip;
                ap.AllowAutoUndress = autoUndress;
                if (iterIgnoreRequireExisting) ap.IgnoreRequireExisting = true;
                // asked in ForceExecute1 (inside InjectPackageAndExecute), its kojo into this collector
                ap.RequestPermissions = permissionMode == PermissionModeRequest && (!resolveInEvent || iteration == 0);
                ap.ResolveInEvent = firstEventRound;
                ap.AuthoredSexSceneEntry = sceneEntry;
                if (ap is ActionPackage_Sex sexApVol)
                {
                    if (exec.birthVolume > 0f) sexApVol.birthVolume = exec.birthVolume;
                    if (!string.IsNullOrEmpty(exec.birthObjectName)) sexApVol.birthObjectName = exec.birthObjectName;
                }
                if (isDevicePulse)
                {
                    ap.devicePulseOrgan = EquipmentEventUtility.GetEventEquipmentOrgan(owner);
                    ap.devicePulseStrength = EquipmentEventUtility.GetEventEquipmentItem(owner)?.Comp_Vibrator?.CurrentLevelDef?.strength ?? 0f;
                }
                if (ap is ActionPackage_ItemSex itemSexAP)
                {
                    var eqItem = EquipmentEventUtility.GetEventEquipmentItem(owner);
                    itemSexAP.itemSexSourceItem = eqItem;
                    itemSexAP.itemSexSourceRef = eqItem != null ? eqItem.RefID : -1;
                    itemSexAP.itemSexTargetOrgan = EquipmentEventUtility.GetEventEquipmentOrgan(owner);
                    itemSexAP.allowSelfOccupiedOrgan = eqItem != null && owner.Self?.Body != null && owner.Self.Body.IsEquipped(eqItem.RefID);
                }
                else if (isFitEvent && ap.targetCOM is COM_SexToy)
                {
                    // a fit event's preparation act (lick / deepthroat the toy): this exact toy, not the first one found
                    var eqItem = EquipmentEventUtility.GetEventEquipmentItem(owner);
                    ap.presetToyItemRef = eqItem != null ? eqItem.RefID : -1;
                }
                else if (isEquipEvent && !isDevicePulse)
                {
                    ap.devicePulseOrgan = EquipmentEventUtility.GetEventEquipmentOrgan(owner);
                    ap.IgnoreRequireExisting = true;
                }
                ApplyEventInjectedTags(ap, exec.injectedDoerTags, exec.injectedReceiverTags, exec.injectedCOMTags, exec.firstExpKojoID, exec.preventFirstExperience);
                ConfigureEventRequest(owner, ap, acceptRound);
                if (!ap.Validate())
                {
                    if (iterCom != com)
                    {
                        // Selected upgrade did not validate for this pair (e.g. size/anatomy gate); fall back to base COM.
                        ap = com.MakePackage(job, doerRefs, isSolo ? new List<int>() : new List<int>() { receiver.RefID }, requesterRef);
                        if (ap == null) return Fail("package null", untilClimax);
                        ap.IgnoreStatCost = ignoreStatCost;
                        ap.OptionalStatCost = !ignoreStatCost && (!resolveInEvent || optionalStatCost || iteration > 0);
                        ap.SkipPermissions = permissionMode == PermissionModeSkip;
                        ap.AllowAutoUndress = autoUndress;
                        if (ignoreRequireExisting) ap.IgnoreRequireExisting = true;
                        ap.RequestPermissions = permissionMode == PermissionModeRequest && (!resolveInEvent || iteration == 0);
                        ap.ResolveInEvent = firstEventRound;
                        ap.AuthoredSexSceneEntry = sceneEntry;
                        if (ap is ActionPackage_Sex sexApVolFallback)
                        {
                            if (exec.birthVolume > 0f) sexApVolFallback.birthVolume = exec.birthVolume;
                            if (!string.IsNullOrEmpty(exec.birthObjectName)) sexApVolFallback.birthObjectName = exec.birthObjectName;
                        }
                        ApplyEventInjectedTags(ap, exec.injectedDoerTags, exec.injectedReceiverTags, exec.injectedCOMTags, exec.firstExpKojoID, exec.preventFirstExperience);
                        ConfigureEventRequest(owner, ap, acceptRound);
                        if (!ap.Validate()) return Fail("validation failed: " + (ap.tooltip == null ? "<null tooltip>" : string.Join(" | ", ap.tooltip)), true);
                    }
                    else
                    {
                        return Fail("validation failed: " + (ap.tooltip == null ? "<null tooltip>" : string.Join(" | ", ap.tooltip)), true);
                    }
                }
                if (autoUndress && iteration == 0 && !ap.TryApplyAutoUndressImmediate(owner.EntryResultsSilentActive ? owner.message : collector))
                    return Fail(ap.FailureReason ?? "auto-undress failed", untilClimax);
                // before injection: ForceExecute1 rebuilds the EPs, so this round already runs with the permissions held
                if (permissionMode == PermissionModeGrant) GrantMissingPermissions(owner, ap, owner.EntryResultsSilentActive ? null : collector);

                var occurrences = participants.ToDictionary(c => c, c => c.Body.ClimaxOccurrenceCount);
                var actScopes = new List<IDisposable>();
                var roundCollector = owner.EntryResultsSilentActive ? owner.message
                    : new MessageCollect(true) { accumulateExperience = true, collectAllMessages = true, PlayerDuel = owner.playerDuel };
                if (!owner.EntryResultsSilentActive) roundCollector.exp.numericSink = collector.exp.numericSink;
                ap.SourceEvent = owner;
                try
                {
                    foreach (var actor in participants)
                    {
                        actor.Body.ClearLastInteractedRefs();
                        actScopes.Add(actor.Body.BeginEventAct(collector, iterCom as COM_MadMachine));
                    }
                    injected++;
                    bool injectedOk = job.InjectPackageAndExecute(ap, roundCollector);
                    // Fit narration describes the equipment after injection.
                    if (injectedOk && isFitEvent) ap.LogMessage_Begin(roundCollector);
                    if (!owner.EntryResultsSilentActive)
                    {
                        // Keep round 0's AC/permissions/refusal lines and accumulate EXP + climax/first-exp across every round.
                        var mergeMask = MessageCollectSections.Exp | MessageCollectSections.KojoAfter | MessageCollectSections.After;
                        if (iteration == 0) mergeMask |= MessageCollectSections.Checks | MessageCollectSections.Before | MessageCollectSections.Kojo;
                        collector.MergeSections(roundCollector, mergeMask, clear: true);
                    }
                    if (!injectedOk) { onFailure?.Invoke("package injection failed"); return false; }
                    if (owner.CapturingAP) owner.CaptureAPPortraits(ap);
                    // the result kojo and optional DC check of the latest accepted round are attached before the single selective flush
                    if (report != null) report.Record(ap, participantRefs);
                    else lastKojo = new List<KojoCollector>(ap.ResultKojo);
                    if (report == null && (showCheck || resolveInEvent) && !string.IsNullOrEmpty(ap.CheckResultText))
                    {
                        lastCheck = new DescriptionCollector(ap.CheckResultText, participantRefs);
                        lastCheck.message_excludeRelated = ap.CheckResultText;
                        lastCheck.tooltip = ap.CheckResultTooltip;
                    }
                    if (firstEventRound && (!ap.requestAccepted || !ap.executeSuccessful))
                    {
                        onFailure?.Invoke(!ap.requestAccepted ? "request refused" : "execution failed");
                        return false;
                    }

                    // An internal check may already have granted the climax. Compare occurrences, not the
                    // return value of a second check (which also reports lingering blockage as true).
                    using (EraDuelTiming.Measure(EraDuelTiming.Phase.Climax))
                        foreach (var actor in participants) actor.Body.CheckClimax(collector);
                    // Accumulated EXP skips the usual closing description. Its conditions rely on
                    // this round's flags, which disposing the event act below will clear.
                    if (narrateCommand)
                    {
                        bool climaxed = false;
                        foreach (var actor in participants)
                            if (actor.Body.ClimaxOccurrenceCount != occurrences[actor]) { climaxed = true; break; }
                        LogCommandEnd(ap, collector, iteration + 1 == maxIteration, climaxed);
                    }
                }
                finally
                {
                    ap.SourceEvent = null;
                    ap.ClearDuelMaster();
                    ap.ClearMachineControl();
                    ap.IgnoreStatCost = false;
                    ap.OptionalStatCost = false;
                    ap.ForceAccept = false;
                    ap.IgnoreCoverage = false;
                    ap.SkipPermissions = false;
                    ap.RequestPermissions = false;
                    ap.ResolveInEvent = false;
                    ap.IgnoreRequireExisting = false;
                    ap.presetToyItemRef = -1;
                    try
                    {
                        foreach (var actor in participants)
                        {
                            if (actor.Body.ClimaxOccurrenceCount != occurrences[actor]) completed.Add(actor);
                            // SkillManager banks grants per round; event APs do not advance the round.
                            // Commit now so the next AP sees the same earned experience in full and skip.
                            using (EraDuelTiming.Measure(EraDuelTiming.Phase.Skills))
                                actor.Skills.FinalizeExperience();
                        }
                    }
                    finally
                    {
                        for (int i = actScopes.Count - 1; i >= 0; i--) actScopes[i].Dispose();
                    }
                }

                if (sceneEntry && !ap.executeSuccessful) return Fail("authored sex scene entry execution failed");
                completedIterations++;
                if (exec.stopAtFirstClimax && completed.Count > 0) { succeeded = true; return true; }
                if (sceneEntry) { succeeded = true; return true; }
                if (untilClimax && required.All(completed.Contains)) { succeeded = true; return true; }
                if (untilClimax && (iteration + 1) % 5 == 0)
                {
                    var pending = required.Where(c => !completed.Contains(c)).ToList();
                    if (!pending.Any(c => (c.Stats.SexStimulation?.UnclampedSeverity ?? 0f) > checkpoints[c])) return Fail("5-iteration no-progress", true);
                    foreach (var actor in pending) checkpoints[actor] = actor.Stats.SexStimulation?.UnclampedSeverity ?? 0f;
                }
            }
            if (!untilClimax) { succeeded = true; return true; }
            if (exec.allowLimitWithoutClimax && completedIterations > 0) { succeeded = true; return true; }
            return Fail("iteration limit reached before required climax", true);
        }
        finally
        {
            owner.AppendStrings[exec.arguments[0] + "_climaxed"] = new List<string>() { doers.Any(completed.Contains) ? "true" : "false" };
            if (!isSolo) owner.AppendStrings[exec.arguments[1] + "_climaxed"] = new List<string>() { receivers.Any(completed.Contains) ? "true" : "false" };
            if (resolveInEvent)
            {
                // Select command dialogue once, without filtering earlier entries on owner.message.
                if (report != null) collector.FilterAPKojo(report.Mode == APKojoMode.None);
                // Option APs register all collected sections onto owner.message without auto-flushing;
                // the following event entry decides which sections to flush (e.g. DC on success, AC on failure).
                if (succeeded && lastCheck != null) collector.AddMessage_Results(lastCheck);
                // An accepted command can finish rounds without meeting the event's climax requirement.
                if (lastKojo != null && (succeeded || (narrateCommand && completedIterations > 0)))
                    foreach (var kol in lastKojo) collector.AddKojo(kol);
                if (!owner.EntryResultsSilentActive)
                    owner.message.MergeSections(collector, MessageCollectSections.All, clear: true);
            }
            else
            {
                if (succeeded)
                {
                    if (lastCheck != null) collector.AddMessage_Checks(lastCheck);
                    if (lastKojo != null) foreach (var kol in lastKojo) collector.AddKojo(kol);
                }
                var keep = MessageCollectSections.Checks | MessageCollectSections.Before | MessageCollectSections.Kojo
                    | MessageCollectSections.KojoAfter | MessageCollectSections.After
                    | (showExp ? MessageCollectSections.Exp : MessageCollectSections.None);
                try { Flush(keep); }
                catch
                {
                    if (!skipJobSwap) foreach (var doer in doers) doer.ChangeCurrentJob(previousJobs[doer]);
                    owner.SilentFamily = previousFamily;
                    throw;
                }
            }
            try
            {
                // Entry APs commit scene membership themselves; no interaction-job staging was done.
                if (!skipJobSwap) foreach (var doer in doers) doer.ChangeCurrentJob(previousJobs[doer]);
            }
            finally { owner.SilentFamily = previousFamily; }
        }
    }

    public static bool Execute(EventInstance owner, Event.EventEntry.Executor exec)
    {
        try
        {
            bool success;
            using (owner.EntryResultsSilentActive ? MessageCollect.SuppressPresentation(owner.message) : null)
                success = ExecuteResult(owner, exec);
            if (!success && owner.EntryResultsReuseDepth == 0) owner.EndEntryResultsSilent(true);
            // A false comparison is ordinary branch selection, not an aborted AP sequence.
            if (!success && owner.EntryResultsReuseDepth == 0
                && (exec.Type == Event.EventEntry.ExecutionType.ExecuteAPOnSingleChara
                    || exec.Type == Event.EventEntry.ExecutionType.ExecuteSexAPOnSingleCharaTillClimax
                    || exec.Type == Event.EventEntry.ExecutionType.ExecuteEntryResultsSilent)) owner.EndAPExperienceBatch(true);
            return success;
        }
        catch
        {
            if (owner.EntryResultsReuseDepth == 0) owner.EndEntryResultsSilent(true);
            if (owner.EntryResultsReuseDepth == 0) owner.EndAPExperienceBatch(true);
            throw;
        }
    }

    /// <summary>
    /// StartEvent Result for one self (null = no-actor event). Skipped before anything is built when its cooldown or
    /// running instance would refuse it anyway (EventManager.BlockedWithoutTargets); an instance failing validation is
    /// not handed to the EventManager. injectKey ("" = none) binds owner.Self in a list of its own per started event.
    /// </summary>
    static void StartEventResult(EventInstance owner, EventManager handler, Character_Trainable self, Event def, string label,
        string injectKey, List<string> features)
    {
        if (handler.BlockedWithoutTargets(def, self)) return;
        var ev = new EventInstance(self, def.ID, label, immediateInit: false);
        if (features != null) ev.AppendStrings[ExpeditionUtility.FeatureKeywordsKey] = new List<string>(features);
        if (injectKey != "") ev.Targets.Add(injectKey, new List<Character_Trainable>() { owner.Self });
        ev.LoadNext(def, label);
        if (!ev.isValid) return;
        handler.StartEvent(ev, false);
    }

    static bool ExecuteResult(EventInstance owner, Event.EventEntry.Executor exec)
    {
        //Debug.Log($"Execute option type {exec.Type}");
        bool debug = scr_System_CentralControl.current != null && scr_System_CentralControl.current.LogPrefs.DLog_Events_Execute;
        if (owner.silent && ExpeditionSilentRunner.IsForbidden(exec.Type))
        {
            Debug.LogWarning($"{exec.Type} is not allowed in a silent run (event {owner.CurrentEventID}) - skipped");
            return false;
        }
        switch (exec.Type)
        {
            case Event.EventEntry.ExecutionType.BeginAPExperienceBatch:
                if (exec.arguments.Count != 0) return false;
                owner.BeginAPExperienceBatch();
                return true;
            case Event.EventEntry.ExecutionType.FlushAPReport:
                if (exec.arguments.Count != 1 || string.IsNullOrEmpty(exec.arguments[0])) return false;
                owner.FlushAPReport(exec.arguments[0]);
                return true;
            case Event.EventEntry.ExecutionType.EndAPExperienceBatch:
                return exec.arguments.Count == 0 && owner.EndAPExperienceBatch();
            case Event.EventEntry.ExecutionType.BeginEntryResultsSilent:
                if (exec.arguments.Count != 0) return false;
                owner.BeginEntryResultsSilent();
                return true;
            case Event.EventEntry.ExecutionType.EndEntryResultsSilent:
                return exec.arguments.Count == 0 && owner.EndEntryResultsSilent();
            case Event.EventEntry.ExecutionType.ExecuteEntryResultsSilent:
                return ExecuteEntryResultsSilent(owner, exec);
            case Event.EventEntry.ExecutionType.FullHPRecovery:
                if (exec.arguments.Count < 1)
                {
                    return false;
                }
                List<Character_Trainable> fullhpRec_targets = new List<Character_Trainable>();
                if (exec.arguments[0] == "self") fullhpRec_targets.Add(owner.Self);
                else if (owner.Targets.ContainsKey(exec.arguments[0]))
                {
                    fullhpRec_targets.AddRange(owner.Targets[exec.arguments[0]]);
                }
                if (fullhpRec_targets.Count < 1)
                {
                    return false;
                }

                foreach (var c in fullhpRec_targets)
                {
                    if (c.Stats.HP == null) continue;
                    c.Stats.HP.RestoreMax();// RestoreAll();
                }
                return true;
            case Event.EventEntry.ExecutionType.FullRecovery:
                if (exec.arguments.Count < 1)
                {
                    return false;
                }
                bool prepareForEvent = false;
                if (exec.arguments.Count > 1 && !bool.TryParse(exec.arguments[1], out prepareForEvent)) return false;
                List<Character_Trainable> fullRec_targets = new List<Character_Trainable>();
                if (exec.arguments[0] == "self") fullRec_targets.Add(owner.Self);
                else if (owner.Targets.ContainsKey(exec.arguments[0]))
                {
                    fullRec_targets.AddRange(owner.Targets[exec.arguments[0]]);
                }
                if (fullRec_targets.Count < 1)
                {
                    return false;
                }
                
                foreach (var c in fullRec_targets)
                {
                    if (prepareForEvent) DisruptSleepForEvent(c, owner, true);
                    c.Stats.RestoreAll();
                    if (prepareForEvent)
                    {
                        c.Stats.AfterClimax?.SeveritySet(0);
                        c.Body?.ResetEventClimaxBlocker();
                    }
                }
                return true;

            case Event.EventEntry.ExecutionType.ModStatEXValue:
                if (exec.arguments.Count < 3)
                { 
                    return false; 
                }
                if (scr_System_Serializer.current.index_StatsExtended.GetByID(exec.arguments[1]) == null)
                {
                    return false;
                }
                List<Character_Trainable> targets = new List<Character_Trainable>();
                if (exec.arguments[0] == "self") targets.Add(owner.Self);
                else if (owner.Targets.ContainsKey(exec.arguments[0]))
                {
                    targets.AddRange(owner.Targets[exec.arguments[0]]);
                }
                if (targets.Count < 1) {
                    return false;
                }
                float value = 0f;
                if (!float.TryParse(exec.arguments[2], out value))
                {
                    return false;
                }
                foreach (var c in targets)
                {
                    if (!c.Stats.HasStat(exec.arguments[1])) continue;
                    var stat = c.Stats.GetStatEx(exec.arguments[1]);
                    if (stat == null) continue;
                    var previous = stat.Value;
                    if (c.Stats.ModStatValue(exec.arguments[1], value))
                    {
                        var delta = stat.Value - previous;
                        if (delta != 0) owner.message.exp.AddStats(c.RefID, exec.arguments[1], delta);
                    }
                }
                return true;
            case Event.EventEntry.ExecutionType.GetKojoEntry:
                if (exec.arguments.Count >= 4)
                {
                    List<Character_Trainable> requestlist = new List<Character_Trainable>(), targetlist = new List<Character_Trainable>();
                    if (exec.arguments[0] == "self" && owner.Self != null) requestlist.Add(owner.Self);
                    else if (owner.Targets.TryGetValue(exec.arguments[0], out requestlist)) { }
                    else
                    {
                        // cannot find
                        Debug.LogError($"error in Event GetKojoEntry, cannot find actor key {exec.arguments[0]} for requestlist");
                        return false;
                    }
                    if (exec.arguments[1] == "self" && owner.Self != null) targetlist.Add(owner.Self);
                    else if (owner.Targets.TryGetValue(exec.arguments[1], out targetlist)) { }
                    else
                    {
                        // cannot find
                        Debug.LogError($"error in Event GetKojoEntry, cannot find actor key {exec.arguments[1]} for targetlist");
                        return false;
                    }
                    // var requestlist = exec.arguments[0] == "self" && owner.Self != null ? new List<Character_Trainable>() { owner.Self } : owner.Targets[exec.arguments[0]];
                    //var targetlist = owner.Targets[exec.arguments[1]];
                    if (requestlist.Count < 1 || targetlist.Count < 1)
                    {
                        Debug.LogError($"GetKojoEntry earlyexit requestlist.Count < 1 || targetlist.Count < 1");
                        return false;
                    }
                    if (exec.arguments[2].Length < 1 || exec.arguments[3].Length < 1) return false;
                    List<string> texts = new List<string>();
                    // debug text only built while DLog_Events_Execute is on (null-conditional Add skips its argument)
                    List<string> texts_debug = debug ? new List<string>() : null;
                    owner.usedKojoKeys ??= new HashSet<string>();
                    var prevExclude = ResponseEntry.Variant.ActiveExcludeResponseKeys;
                    ResponseEntry.Variant.ActiveExcludeResponseKeys = owner.usedKojoKeys;
                    try
                    {
                        foreach (var i in requestlist)
                        {
                            var randtarget = Utility.GetRandomElement(targetlist);
                            var rel = i.Relationships.FindRelationshipWith(randtarget);
                            if (rel != null)
                            {
                                texts_debug?.Add($"fetching kojo self {rel.Owner.FirstName} targe {rel.Target.FirstName} ID {exec.arguments[2]}");
                            }
                            var kol = new KojoCollector(i, ResolveKojoFetchID(i, randtarget, exec.arguments[2]));
                            kol.LoadRel(rel);
                            kol = i.Relationships.GetKOJOMessage_Suffix(kol, null);
                            if (kol != null)
                            {
                                kol.ReplaceString("$self$", i.FirstName);
                                kol.ReplaceString("$target$", randtarget.FirstName);
                                kol.DumpMessage(texts);
                            }
                        }
                    }
                    finally
                    {
                        ResponseEntry.Variant.ActiveExcludeResponseKeys = prevExclude;
                    }
                    var storeMode = exec.arguments.Count >= 5 ? exec.arguments[4] : "";
                    StoreKojoAppendStrings(owner, exec.arguments[3], texts, storeMode);

                    if (debug) Debug.Log($"GetKojoEntry result {exec.arguments[3]} : [{String.Join(" | ", texts)}] debugmsg [{String.Join("|", texts_debug)}]");
                    return texts.Count > 0;
                }
                else return false;
            case Event.EventEntry.ExecutionType.GetKojoEntryFromAppendStrings:
                if (exec.arguments.Count >= 4 )
                {
                    List<Character_Trainable> requestlist = new List<Character_Trainable>(), targetlist = new List<Character_Trainable>();
                    if (exec.arguments[0] == "self" && owner.Self != null) requestlist.Add(owner.Self);
                    else if (owner.Targets.TryGetValue(exec.arguments[0], out requestlist)) { }
                    else
                    {
                        // cannot find
                        Debug.LogError($"error in Event GetKojoEntry, cannot find actor key {exec.arguments[0]} for requestlist");
                        return false;
                    }
                    if (exec.arguments[1] == "self" && owner.Self != null) targetlist.Add(owner.Self);
                    else if (owner.Targets.TryGetValue(exec.arguments[1], out targetlist)) { }
                    else
                    {
                        // cannot find
                        Debug.LogError($"error in Event GetKojoEntry, cannot find actor key {exec.arguments[1]} for targetlist");
                        return false;
                    }
                    if (requestlist.Count < 1 || targetlist.Count < 1) return false;
                    if (exec.arguments[2].Length < 1 || exec.arguments[3].Length < 1) return false;
                    List<string> texts = new List<string>();
                    string request = "";
                    if (owner.AppendStrings.TryGetValue(exec.arguments[2], out var keys))
                    {
                        request = String.Join("", keys);
                    } else return false;
                    foreach (var i in requestlist)
                    {
                        var randtarget = Utility.GetRandomElement(targetlist);
                        var rel = i.Relationships.FindRelationshipWith(randtarget);
                        var kol = new KojoCollector(i, ResolveKojoFetchID(i, randtarget, request));
                        kol.LoadRel(rel);
                        kol = i.Relationships.GetKOJOMessage_Suffix(kol, null);
                        if (kol != null)
                        {
                            kol.ReplaceString("$self$", i.FirstName);
                            kol.ReplaceString("$target$", randtarget.FirstName);
                            kol.DumpMessage(texts);
                        }
                        //var msg = i.Relationships.Personality.GetKOJOMessage(exec.arguments[2], new List<EvaluationPackage>(), new List<EvaluationPackage>(), rel);
                        // msg.message = msg.message.Replace("$self$", i.FirstName).Replace("$target$", randtarget.FirstName);
                        //if (msg.message.Length > 0) texts.Add(msg.message);
                    }
                    var storeMode = exec.arguments.Count >= 5 ? exec.arguments[4] : "";
                    StoreKojoAppendStrings(owner, exec.arguments[3], texts, storeMode);
                    return texts.Count > 0;
                }
                else return false;
            case Event.EventEntry.ExecutionType.JumpToLabel:
                if (exec.arguments.Count != 2)
                {
#if UNITY_EDITOR
                    if (debug) Debug.LogError("jumptolabel does not have enough arguments");
#endif
                    return false;
                }
                else
                {
#if UNITY_EDITOR
                    if (debug) Debug.Log($"JumpToLabel {exec.arguments[0]} {exec.arguments[1]}");
#endif
                    owner.LoadNext(exec.arguments[0], exec.arguments[1]);
                    return true;
                }
            case Event.EventEntry.ExecutionType.EventEnd:
                return false;
            case Event.EventEntry.ExecutionType.FindJoinableAP:
                if (owner.FunctionCalls.ContainsKey("FindJoinableAP_Callback"))
                {
                    var callbacks = owner.FunctionCalls["FindJoinableAP_Callback"];
                    if (callbacks.Count > 0)
                    {
                        return true;
                    }
                    else
                    {
                        owner.FunctionCalls.Remove("FindJoinableAP_Callback");
                    }
                }
                if (exec.arguments.Count >= 2 && owner.Self != null)
                {
                    Memory_Response forceResponse = Memory_Response.None;
                    if (exec.arguments.Count >= 3 && Enum.TryParse(exec.arguments[2], out forceResponse))
                    {
                        //
                    }
                    else
                    {
                        forceResponse = Memory_Response.None;
                    }
                    var targetList = owner.Targets[exec.arguments[0]];
                    var target = targetList.Count < 1 ? null : Utility.GetRandomElement(targetList);
                    var targetJob = target == null ? null : target.CurrentJob;
                    // lambdas capture block locals, never the owner/exec parameters: a captured parameter makes the
                    // compiler allocate the closure on every ExecuteResult call, whatever the result type
                    var joinTag = exec.arguments[1];
                    var packages = targetJob == null ? new List<ActionPackage>() : targetJob.GetExistingPackages(target, false, false, false).FindAll(x => x.AllowJoining && (joinTag == "" || x.ComTags.Contains(joinTag)));
                    if (packages.Count < 1)
                    {
                        if (debug) Debug.Log($"JoinTargetJob cannot find package containg keyword [{exec.arguments[1]}], key[{exec.arguments[0]}] targs[{targetList.Count} targ[{(target == null ? "null" : target.FirstName)}");
                        return false;
                    }
                    if (debug) Debug.Log($"JoinTargetJob found {packages.Count} joinable packages, rand select");

                    var randpackage = Utility.GetRandomElement(packages);
                    if (randpackage != null)
                    {
                        var callbacks = new List<Action>();
                        owner.FunctionCalls.Add("FindJoinableAP_Callback", callbacks);
                        var joinOwner = owner;
                        callbacks.Add(() => randpackage.JoinAP(joinOwner.Self, forceResponse, true));

                        var c = owner.Self;
                        var pl2 = randpackage;
                        var rel = c.Relationships.FindRelationshipWith(target);
                        var ev = owner;
                        var empty = new List<string>() { "" };

                        var msg1 = new KojoCollector(c, pl2.targetCOM.ID, "_Tryjoin");
                        msg1.LoadRel(rel);
                        msg1 = c.Relationships.GetKOJOMessage_Suffix(msg1, null);
                        var texts1 = new List<string>();
                        msg1?.DumpMessage(texts1);
                        ev.AppendStrings.Add("kojo_tryjoin", texts1.Count > 0 ? texts1 : empty);

                        var msg2 = new KojoCollector(c, pl2.targetCOM.ID, "_Joined");
                        msg2.LoadRel(rel);
                        msg2 = c.Relationships.GetKOJOMessage_Suffix(msg2, null);
                        var texts2 = new List<string>();
                        msg2?.DumpMessage(texts2);
                        ev.AppendStrings.Add("kojo_joined", texts2.Count > 0 ? texts2 : empty);

                        var msg3 = new KojoCollector(c, pl2.targetCOM.ID, "_Join_Refused");
                        msg3.LoadRel(rel);
                        msg3 = c.Relationships.GetKOJOMessage_Suffix(msg3, null);
                        var texts3 = new List<string>();
                        msg3?.DumpMessage(texts3);
                        ev.AppendStrings.Add("kojo_join_refused", texts3.Count > 0 ? texts3 : empty);

                        return true;
                    }
                }
                return false;
            case Event.EventEntry.ExecutionType.TryJoinTargetJob:
                if (owner.FunctionCalls.ContainsKey("FindJoinableAP_Callback"))
                {
                    var callbacks = owner.FunctionCalls["FindJoinableAP_Callback"];
                    if (callbacks.Count > 0)
                    {
                        foreach (var call in callbacks) call.Invoke();
                        return true;
                    }
                    else
                    {
                        owner.FunctionCalls.Remove("FindJoinableAP_Callback");
                    }
                }
                if (exec.arguments.Count >= 2)
                {

                    Memory_Response forceResponse = Memory_Response.None;
                    if (exec.arguments.Count >= 3 && Enum.TryParse(exec.arguments[2], out forceResponse))
                    {
                        //
                    }
                    else
                    {
                        forceResponse = Memory_Response.None;
                    }
                    var targetList = owner.Targets[exec.arguments[0]];
                    var target = targetList.Count < 1 ? null : Utility.GetRandomElement(targetList);
                    var targetJob = target == null ? null : target.CurrentJob;
                    var joinTag = exec.arguments[1];
                    var packages = targetJob == null ? new List<ActionPackage>() : targetJob.GetExistingPackages(target, false, false, false).FindAll(x => x.AllowJoining && (joinTag == "" || x.ComTags.Contains(joinTag)));
                    if (packages.Count < 1)
                    {
                        if (debug) Debug.Log($"JoinTargetJob cannot find package containg keyword [{exec.arguments[1]}], key[{exec.arguments[0]}] targs[{targetList.Count} targ[{(target == null ? "null" : target.FirstName)}");
                        return false;
                    }
                    if (debug) Debug.Log($"JoinTargetJob found {packages.Count} joinable packages, rand select");

                    var randpackage = Utility.GetRandomElement(packages);
                    var joined = randpackage.JoinAP(owner.Self, forceResponse, true);
                    // Kojo-started NPC joins do not pass through FindJoinableAP's text injection.
                    if (joined && owner.CurrentEventID == "RequestJoin" && !owner.AppendStrings.ContainsKey("kojo_joined"))
                        owner.AppendStrings.Add("kojo_joined", new List<string>() { "" });
                    return joined;
                }
                else
                {
                    return false;
                }
            case Event.EventEntry.ExecutionType.TryJoinPrivacyAction:
            {
                if (owner.Self == null || exec.arguments.Count < 1) return false;
                if (!owner.Targets.TryGetValue(exec.arguments[0], out var privacyOwners) || privacyOwners.Count < 1) return false;
                var privacyOwner = privacyOwners[0];
                if (!RequestLeaveUtility.TryGetJoinablePrivacyAction(privacyOwner, owner.Self, out var privacyAP, out _)) return false;

                // the joiner's kojo for the joined command, set before joining so the refusal line has it too (as FindJoinableAP)
                var joinRel = owner.Self.Relationships.FindRelationshipWith(privacyOwner);
                string[] joinSuffixes = { "_Tryjoin", "_Joined", "_Join_Refused" };
                string[] joinKeys = { "kojo_tryjoin", "kojo_joined", "kojo_join_refused" };
                for (int i = 0; i < joinSuffixes.Length; i++)
                {
                    var kol = new KojoCollector(owner.Self, privacyAP.targetCOM.ID, joinSuffixes[i]);
                    kol.LoadRel(joinRel);
                    kol = owner.Self.Relationships.GetKOJOMessage_Suffix(kol, null);
                    var texts = new List<string>();
                    kol?.DumpMessage(texts);
                    owner.AppendStrings[joinKeys[i]] = texts.Count > 0 ? texts : new List<string>() { "" };
                }
                return privacyAP.JoinAP(owner.Self, Memory_Response.None, true);
            }
            case Event.EventEntry.ExecutionType.SetJoinablePrivacyActionName:
            {
                if (owner.Self == null || exec.arguments.Count < 2) return false;
                if (!owner.Targets.TryGetValue(exec.arguments[0], out var nameOwners) || nameOwners.Count < 1) return false;
                if (!RequestLeaveUtility.TryGetJoinablePrivacyAction(nameOwners[0], owner.Self, out var nameAP, out var nameJoined)) return false;
                owner.AppendStrings[exec.arguments[1]] = new List<string>() { FormatJoinablePrivacyActionName(nameJoined, owner.Self, nameOwners[0]) };
                bool wantTooltip = exec.arguments.Count >= 3 && exec.arguments[2] != "";
                bool wantBlock = exec.arguments.Count >= 4 && exec.arguments[3] != "";
                if (wantTooltip || wantBlock)
                {
                    var joinTooltip = BuildJoinPreviewTooltip(nameAP, nameJoined, out var joinBlock);
                    if (wantTooltip) owner.AppendStrings[exec.arguments[2]] = new List<string>() { joinTooltip };
                    if (wantBlock) owner.AppendStrings[exec.arguments[3]] = new List<string>() { joinBlock };
                }
                return true;
            }
            case Event.EventEntry.ExecutionType.SetMemoryNameOverride:
            {
                if (exec.arguments.Count < 4 || !bool.TryParse(exec.arguments[3], out var showRoomName)) return false;
                bool createIfMissing = false, replaceDescription = false;
                if (exec.arguments.Count >= 5 && !bool.TryParse(exec.arguments[4], out createIfMissing)) return false;
                if (exec.arguments.Count >= 6 && !bool.TryParse(exec.arguments[5], out replaceDescription)) return false;
                var descriptionSource = exec.arguments.Count >= 7 ? exec.arguments[6] : "argument";
                if (descriptionSource != "argument" && descriptionSource != "silentLines") return false;
                if (!TryResolveExecTargets(owner, exec.arguments[0], out var memoryTargets) || memoryTargets == null) return false;

                var calledAt = scr_System_Time.current.getCurrentTime();
                var title = UtilityEX.ParseEventEntry(owner, LocalizeDictionary.QueryThenParse(exec.arguments[1]));
                var descriptionFallback = UtilityEX.ParseEventEntry(owner, LocalizeDictionary.QueryThenParse(exec.arguments[2]));
                var description = descriptionFallback;
                if (descriptionSource == "silentLines" && owner.SilentSink?.Lines != null)
                {
                    // Snapshot only lines already captured; the executing Line is captured after its Results.
                    var lines = owner.SilentSink.Lines.ToArray();
                    var captured = string.Join("\n", lines);
                    if (!string.IsNullOrWhiteSpace(captured)) description = captured;
                }
                bool updated = false;
                foreach (var actor in memoryTargets.Where(c => c != null).Distinct())
                {
                    // A bound expedition log is authoritative, including when Touch could not move it to now.
                    // Unbound events retain the existing current-EndTime lookup and creation semantics.
                    var entry = owner.LogMemoryResolver != null
                        ? owner.LogMemoryResolver(actor, createIfMissing)
                        : actor.Memory?.Entries.LastOrDefault(e => e.EndTime.Ticks == calledAt.Ticks);
                    if (entry == null && createIfMissing && owner.LogMemoryResolver == null)
                        entry = actor.Memory?.AddEntryMSG(description, new List<string> { "forbidMerge" });
                    if (entry == null) continue;
                    entry.entryDescription = title;
                    entry.explicitTitleOverride = true;
                    if (replaceDescription) entry.descriptionOverride = description;
                    else if (!string.IsNullOrWhiteSpace(description)) entry.memInstanceDescription.Add(description);
                    entry.disableRoomName = !showRoomName;
                    entry.RefreshCache();
                    updated = true;
                }
                return updated;
            }
            case Event.EventEntry.ExecutionType.LogMemoryEntry:
                if (exec.arguments.Count >= 2)
                {
                    var memstring = LocalizeDictionary.QueryThenParse(exec.arguments[1]);
                    memstring = UtilityEX.ParseEventEntry(owner, memstring);
                    if (exec.arguments[0] == "self" && owner.Self != null)
                    {
                        owner.Self.Memory.AddEntryMSG(memstring, new List<string>() { "forbidMerge" });
                    }
                    else if (owner.Targets.TryGetValue(exec.arguments[0], out var targs) && targs.Count > 0)
                    {
                        foreach(var i in targs)
                        {
                            i.Memory.AddEntryMSG(memstring, new List<string>() { "forbidMerge" });
                        }
                    }
                }
                return false;
            case Event.EventEntry.ExecutionType.LogMemoryEntryWithAppend:
                if (exec.arguments.Count >= 4 && bool.TryParse(exec.arguments[3], out var logMemMergeWithAll))
                {
                    var memDesc = LocalizeDictionary.QueryThenParse(exec.arguments[1]);
                    memDesc = UtilityEX.ParseEventEntry(owner, memDesc);

                    if (!owner.AppendStrings.TryGetValue(exec.arguments[2], out var appendMessages) || appendMessages.Count < 1) return false;

                    if (exec.arguments[0] == "self" && owner.Self != null)
                    {
                        owner.Self.Memory.AddEntryWithAppend(memDesc, appendMessages, new List<string>(), -1, logMemMergeWithAll);
                        return true;
                    }
                    else if (owner.Targets.TryGetValue(exec.arguments[0], out var targs) && targs.Count > 0)
                    {
                        foreach (var i in targs)
                        {
                            i.Memory.AddEntryWithAppend(memDesc, appendMessages, new List<string>(), -1, logMemMergeWithAll);
                        }
                        return true;
                    }
                }
                return false;
            case Event.EventEntry.ExecutionType.RevealFaction:
                if (exec.arguments.Count >= 1)
                {
                    var revealFaction = scr_System_CampaignManager.current.FindFactionByID(exec.arguments[0]);
                    if (revealFaction == null) return false;

                    revealFaction.hiddenOnWorldMap = false;

                    if (!owner.EntryResultsSilentActive && exec.arguments.Count >= 2 && bool.TryParse(exec.arguments[1], out var revealLogMessage) && revealLogMessage)
                    {
                        var message = LocalizeDictionary.QueryThenParse("event_revealFaction").Replace("$faction_name$", revealFaction.FactionDisplayName);
                        if (owner.silent) { owner.SilentSink?.AddTooltip(message); return true; }
                        var desc = new DescriptionCollector(message, owner.Self == null || owner.Self.CurrentRoom == null ? VisibilityLevel.Global : VisibilityLevel.Roomwide);
                        if (owner.Self != null && owner.Self.CurrentRoom != null) owner.Self.CurrentRoom.NotifyDescCollect(desc, MessageCollect_Type.after);
                        var snap = owner.CurrentUISpec.Clone();
                        var logOwner = owner;
                        // animate:false -- if this Result sits alongside a Line's own text, an immediate (animate:true) draw
                        // can fire in the same synchronous batch right after that line auto-completes and empties the display
                        // queue, clearing the AVG box before the line ever gets rendered. Queuing normally avoids that race.
                        scr_UpdateHandler.current.AddEventCallback(() => scr_System_CampaignManager.current.AddLog(desc, logOwner.Self, false, null, snap, logOwner.playerDuel));
                    }

                    return true;
                }
                return false;
            case Event.EventEntry.ExecutionType.SetBGImage:
                owner.CurrentUISpec.BGImagePath = exec.arguments.Count >= 1 ? exec.arguments[0] : "";
                return true;
            case Event.EventEntry.ExecutionType.DeflateInternal:
                // [tagFilter, deleteObject, fullDeflate, deflateStringKey, kojoStringKey, optional memoryStringKey,
                // optional scopeKey, optional excludedTags (pipe-separated)]
                if (exec.arguments.Count >= 5)
                {
                    if (bool.TryParse(exec.arguments[1], out var deleteObject) && bool.TryParse(exec.arguments[2], out var fullDeflate))
                    {
                        var memoryStringKey = exec.arguments.Count >= 6 ? exec.arguments[5] : "";
                        var scopeKey = exec.arguments.Count >= 7 ? exec.arguments[6] : "self";
                        if (!TryResolveExecTargets(owner, scopeKey, out var bathers) || bathers == null
                            || bathers.Count != 1 || bathers[0] == null) return false;
                        var excludedTags = exec.arguments.Count >= 8
                            ? exec.arguments[7]?.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries)
                            : null;
                        return bathers[0].DeflateInternal(owner, exec.arguments[3], exec.arguments[4], memoryStringKey,
                            fullDeflate, deleteObject, exec.arguments[0], excludedTags);
                    }
                }
                return false;
            case Event.EventEntry.ExecutionType.WashTraces:
            case Event.EventEntry.ExecutionType.WipeTraces:
            {
                // [scopeKey, optional reportKey, optional bodyTag...]
                if (exec.arguments.Count < 1 || !TryResolveExecTargets(owner, exec.arguments[0], out var washTargets)
                    || washTargets == null || washTargets.Count != 1 || washTargets[0]?.Body == null) return false;
                string reportKey = exec.arguments.Count >= 2 ? exec.arguments[1] : "";
                List<string> areaTags = null;
                for (int ai = 2; ai < exec.arguments.Count; ai++)
                {
                    if (string.IsNullOrEmpty(exec.arguments[ai])) continue;
                    if (areaTags == null) areaTags = new List<string>();
                    areaTags.Add(exec.arguments[ai]);
                }
                var report = reportKey == "" ? null : new List<string>();
                var action = exec.Type == Event.EventEntry.ExecutionType.WipeTraces ? TraceCleanAction.Wipe : TraceCleanAction.Wash;
                bool cleaned = action == TraceCleanAction.Wipe ? washTargets[0].Body.WipeTraces(areaTags, report) : washTargets[0].Body.WashTraces(areaTags, report);
                if (report != null && report.Count > 0)
                    owner.AppendStrings[reportKey] = new List<string>() { string.Join(LocalizeDictionary.QueryThenParse("trace_clean_separator"), report) };
                return cleaned;
            }
            case Event.EventEntry.ExecutionType.SwallowInternal:
                // [string refkey, string bodyTag, bool fullDeflate, optional string appendKey]
                if (exec.arguments.Count >= 3 && bool.TryParse(exec.arguments[2], out var swallowFullDeflate))
                {
                    List<Character_Trainable> targets1 = null;
                    if (exec.arguments[0] == "self")
                    {
                        if (owner.Self != null) targets1 = new List<Character_Trainable>() { owner.Self };
                    }
                    else if (owner.Targets.TryGetValue(exec.arguments[0], out targets1))
                    {
                        Debug.Log($"SwallowInternal get targets {exec.arguments[0]} {(targets1 == null ? "null": targets1.Count)} currentlabel [{owner.DumpCurrentLine}]");
                    }
                    else
                    {
                        Debug.Log($"SwallowInternal get targets {exec.arguments[0]} {(targets1 == null ? "null" : targets1.Count)} currentlabel [{owner.DumpCurrentLine}]");
                    }

                    if (targets1 == null || targets1.Count < 1) return false;

                    string swallowAppendKey = exec.arguments.Count >= 4 ? exec.arguments[3] : "";
                    List<string> swallowedTags = null;
                    if (swallowAppendKey != "")
                    {
                        // add to an existing entry instead of replacing it (tags already listed are skipped)
                        if (!owner.AppendStrings.TryGetValue(swallowAppendKey, out swallowedTags) || swallowedTags == null) swallowedTags = new List<string>();
                    }

                    bool anySwallowed = false;
                    foreach (var t in targets1) if (t.SwallowInternal(swallowFullDeflate, exec.arguments[1], owner.message.exp, swallowedTags)) anySwallowed = true;

                    if (swallowedTags != null && swallowedTags.Count > 0) owner.AppendStrings[swallowAppendKey] = swallowedTags;
                    return anySwallowed;
                }
                return false;
            case Event.EventEntry.ExecutionType.AlwaysFalse:
                return false;
            case Event.EventEntry.ExecutionType.SetMemberLink:
            {
                if (exec.arguments.Count < 3) return false;
                var linkFaction = scr_System_CampaignManager.current.FindFactionByID(exec.arguments[2]);
                if (linkFaction == null) return false;
                if (!TryResolveExecTargets(owner, exec.arguments[0], out var linkSources) || !TryResolveExecTargets(owner, exec.arguments[1], out var linkTargets))
                {
                    Debug.LogError($"SetMemberLink missing target scopeKey {exec.arguments[0]} or {exec.arguments[1]}");
                    return false;
                }
                var linkTarget = linkTargets.Find(x => x != null);
                if (linkTarget == null) return false;
                string requiredType = exec.arguments.Count >= 4 ? exec.arguments[3] : "";
                foreach (var c in linkSources)
                {
                    if (c == null || c == linkTarget) continue;
                    if (requiredType != "" && !MemberType.Matches(linkFaction.GetMemberType(c), requiredType)) continue;
                    linkFaction.SetMemberLink(c, linkTarget, linkFaction.GetMemberType(c));
                }
                return true;
            }
            case Event.EventEntry.ExecutionType.AddStatus:
            {
                if (exec.arguments.Count < 5 || !float.TryParse(exec.arguments[2], out var statusSeverity)
                    || !int.TryParse(exec.arguments[3], out var minDuration) || !int.TryParse(exec.arguments[4], out var maxDuration)) return false;
                if (!TryResolveExecTargets(owner, exec.arguments[0], out var statusTargets))
                {
                    Debug.LogError($"AddStatus missing target scopeKey {exec.arguments[0]}");
                    return false;
                }
                string removalEvent = exec.arguments.Count >= 6 ? exec.arguments[5] : "";
                foreach (var c in statusTargets)
                {
                    if (c == null) continue;
                    int duration = maxDuration < 0 ? -1 : UnityEngine.Random.Range(Math.Min(minDuration, maxDuration), maxDuration + 1);
                    c.Stats.AddOrModStatus(exec.arguments[1], statusSeverity, duration);
                    var added = c.Stats.FindStatusByExactID(exec.arguments[1]);
                    if (added != null && removalEvent != "") added.onRemoveEventID = removalEvent;
                }
                return true;
            }
            case Event.EventEntry.ExecutionType.GiveBirth:
            {
                if (exec.arguments.Count < 2) return false;
                if (!TryResolveExecTargets(owner, exec.arguments[0], out var mothers))
                {
                    Debug.LogError($"GiveBirth missing target scopeKey {exec.arguments[0]}");
                    return false;
                }
                bool allWaiting = exec.arguments[1] == "all";
                string followup = exec.arguments.Count >= 3 ? exec.arguments[2] : "";
                bool delivered = false;
                foreach (var c in mothers)
                {
                    if (c != null && c.GiveBirth(allWaiting, followup)) delivered = true;
                }
                return delivered;
            }
            case Event.EventEntry.ExecutionType.TickLabor:
            {
                if (exec.arguments.Count < 1) return false;
                if (!TryResolveExecTargets(owner, exec.arguments[0], out var laborTargets))
                {
                    Debug.LogError($"TickLabor missing target scopeKey {exec.arguments[0]}");
                    return false;
                }
                foreach (var c in laborTargets)
                {
                    c?.TickLabor();
                }
                return true;
            }
            case Event.EventEntry.ExecutionType.StartEventChain:
            case Event.EventEntry.ExecutionType.SetChainNext:
            {
                if (exec.arguments.Count < 4 || !int.TryParse(exec.arguments[2], out var delayMin) || !int.TryParse(exec.arguments[3], out var delayMax)) return false;
                int delay = UnityEngine.Random.Range(Math.Min(delayMin, delayMax), Math.Max(delayMin, delayMax) + 1);
                var chains = scr_UpdateHandler.current.EventHandler;
                if (exec.Type == Event.EventEntry.ExecutionType.StartEventChain) return chains.StartChain(exec.arguments[0], owner.Self, exec.arguments[1], delay, owner);
                // always true: a refused request must not make a branch option fall through to the next option
                if (!chains.SetChainNext(exec.arguments[0], owner.Self, exec.arguments[1], delay, owner))
                    Debug.LogWarning($"SetChainNext refused: chain [{exec.arguments[0]}] not active on {owner.Self?.FirstName} or not run by this event");
                return true;
            }
            case Event.EventEntry.ExecutionType.LaunchJob:
            {
                if (exec.jobTemplate == null || !(exec.jobTemplate is I_EventLaunchedJob))
                {
                    Debug.LogError($"LaunchJob: missing jobTemplate, or it does not implement I_EventLaunchedJob");
                    return false;
                }
                var roles = new Dictionary<string, List<Character_Trainable>>();
                foreach (var arg in exec.arguments)
                {
                    int split = arg.IndexOf('=');
                    if (split < 1)
                    {
                        Debug.LogError($"LaunchJob: argument [{arg}] is not role=scopeKey");
                        return false;
                    }
                    // an unresolvable key (e.g. an optional target scope that found nobody) is an empty role - the job decides
                    roles[arg.Substring(0, split)] = TryResolveExecTargets(owner, arg.Substring(split + 1), out var roleCharas)
                        ? roleCharas.FindAll(x => x != null) : new List<Character_Trainable>();
                }
                // fresh copy per launch; characters are stored as refs by the serializer's converter
                // declared type typeof(Job) makes TypeNameHandling.Auto write the root $type, so the concrete subclass survives the copy
                var job = Newtonsoft.Json.JsonConvert.DeserializeObject<Job>(Newtonsoft.Json.JsonConvert.SerializeObject(exec.jobTemplate, typeof(Job), UtilityEX.SerializerSettings), UtilityEX.SerializerSettings);
                if (!(job is I_EventLaunchedJob launched))
                {
                    Debug.LogError($"LaunchJob: copy of {exec.jobTemplate.GetType().Name} lost its type");
                    return false;
                }
                if (!launched.BindRoles(roles, owner)) return false;
                scr_System_CampaignManager.current.Register(job);
                return true;
            }
            case Event.EventEntry.ExecutionType.EvaluateRank:
            {
                if (exec.arguments.Count < 5) return false;
                if (!TryResolveExecTargets(owner, exec.arguments[0], out var rankCharas) || rankCharas.Count == 0 || rankCharas[0] == null) return false;
                var rankMarket = ResolveFactionArg(owner, exec.arguments[2]);
                var rankStudio = exec.arguments.Count >= 6 ? ResolveFactionArg(owner, exec.arguments[5]) : null;
                var advice = new List<string>();
                bool promoted = RankUtility.TryPromote(rankCharas[0], exec.arguments[1], rankMarket, rankStudio, out var rankName, advice);
                owner.AppendStrings[exec.arguments[4]] = new List<string>() { rankName };
                // one entry joined by newlines - multi-entry AppendStrings render comma-joined
                if (!promoted) owner.AppendStrings[exec.arguments[3]] = new List<string>() { string.Join("\n", advice) };
                return promoted;
            }
            case Event.EventEntry.ExecutionType.EvaluateStudioRank:
            {
                if (exec.arguments.Count < 4) return false;
                var studio = ResolveFactionArg(owner, exec.arguments[0]);
                var studioAdvice = new List<string>();
                bool studioPromoted = RankUtility.TryPromoteStudio(studio, exec.arguments[1], out var studioRankName, studioAdvice);
                owner.AppendStrings[exec.arguments[3]] = new List<string>() { studioRankName };
                if (!studioPromoted) owner.AppendStrings[exec.arguments[2]] = new List<string>() { string.Join("\n", studioAdvice) };
                return studioPromoted;
            }
            case Event.EventEntry.ExecutionType.ModStudioRenown:
            {
                if (exec.arguments.Count < 2 || !float.TryParse(exec.arguments[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float renownDelta)) return false;
                var renownFaction = ResolveFactionArg(owner, exec.arguments[0]);
                if (renownFaction == null || renownFaction.SalesManager == null) return false;
                renownFaction.SalesManager.AddRenown(renownDelta);
                return true;
            }
            case Event.EventEntry.ExecutionType.ModMarketShare:
            {
                if (exec.arguments.Count < 3 || !float.TryParse(exec.arguments[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float shareDelta)) return false;
                var shareFaction = ResolveFactionArg(owner, exec.arguments[0]);
                if (shareFaction == null || shareFaction.SalesManager == null) return false;
                shareFaction.SalesManager.BumpMarketShare(exec.arguments[1], shareDelta);
                return true;
            }
            case Event.EventEntry.ExecutionType.GrantClienteleAccess:
            {
                if (exec.arguments.Count < 3) return false;
                var accessSeller = ResolveFactionArg(owner, exec.arguments[0]);
                if (accessSeller == null || accessSeller.SalesManager == null) return false;
                var access = new SalesManager.ClienteleAccess { providerFactionID = exec.arguments[1], clienteleID = exec.arguments[2] };
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                if (exec.arguments.Count >= 4 && exec.arguments[3] != "" && float.TryParse(exec.arguments[3], System.Globalization.NumberStyles.Float, inv, out float commission)) access.commission = commission;
                if (exec.arguments.Count >= 5 && exec.arguments[4] != "" && float.TryParse(exec.arguments[4], System.Globalization.NumberStyles.Float, inv, out float accessShare)) access.startingShare = accessShare;
                if (exec.arguments.Count >= 6 && exec.arguments[5] != "" && Enum.TryParse(exec.arguments[5], out PaymentCadence accessCadence)) access.cadence = accessCadence;
                if (exec.arguments.Count >= 7 && exec.arguments[6] != "" && bool.TryParse(exec.arguments[6], out bool accessPublic)) access.isPublic = accessPublic;
                accessSeller.SalesManager.GrantAccess(access);
                return true;
            }
            case Event.EventEntry.ExecutionType.RevokeClienteleAccess:
            {
                if (exec.arguments.Count < 3) return false;
                var revokeSeller = ResolveFactionArg(owner, exec.arguments[0]);
                if (revokeSeller == null || revokeSeller.SalesManager == null) return false;
                revokeSeller.SalesManager.RevokeAccess(exec.arguments[1], exec.arguments[2]);
                return true;
            }
            case Event.EventEntry.ExecutionType.TerminateJob:
            {
                if (exec.arguments.Count < 1) return false;
                if (!TryResolveExecTargets(owner, exec.arguments[0], out var jobCharas))
                {
                    Debug.LogError($"TerminateJob missing target scopeKey {exec.arguments[0]}");
                    return false;
                }
                string jobType = exec.arguments.Count >= 2 ? exec.arguments[1] : "";
                Func<Job, bool> terminable = j => j is I_EventTerminableJob && (jobType == "" || j.GetType().Name == jobType);
                var jobs = new List<Job>();
                foreach (var c in jobCharas)
                {
                    if (c == null) continue;
                    if (c.CurrentJob != null && terminable(c.CurrentJob) && !jobs.Contains(c.CurrentJob)) jobs.Add(c.CurrentJob);
                    foreach (var j in scr_System_CampaignManager.current.GetSpecialTrackedJobs(c, terminable)) if (!jobs.Contains(j)) jobs.Add(j);
                }
                foreach (var j in jobs) (j as I_EventTerminableJob).TerminateByEvent();
                return jobs.Count > 0;
            }
            case Event.EventEntry.ExecutionType.EndEventChain:
                if (exec.arguments.Count < 1) return false;
                scr_UpdateHandler.current.EventHandler.EndChain(exec.arguments[0], owner.Self);
                return true;
            case Event.EventEntry.ExecutionType.AddRecreationOffer:
            {
                if (exec.arguments.Count < 2 || !int.TryParse(exec.arguments[1], out var offerDayOffset)) return false;
                int offerStart = exec.arguments.Count >= 3 && int.TryParse(exec.arguments[2], out var os) ? os : -1;
                int offerHours = exec.arguments.Count >= 4 && int.TryParse(exec.arguments[3], out var oh) ? oh : -1;
                // "now": every NPC who sees it answers in their next late pass; "dayUpdate" (default): at the next day update
                bool offerAnswerNow = exec.arguments.Count >= 5 && exec.arguments[4] == "now";
                return RecreationUtility.PostOffer(exec.arguments[0], offerDayOffset, offerStart, offerHours, offerAnswerNow);
            }
            case Event.EventEntry.ExecutionType.SetRecreationBooking:
            {
                // start "next" = the next full hour (RecreationUtility.NextHourStart); "param:<key>" = the absolute start
                // hour in Parameters[key] (a slot picked from ListAppointmentSlots - dayOffset ignored)
                int bookStart = RecreationUtility.NextHourStart;
                bool startFromParam = exec.arguments.Count >= 4 && exec.arguments[3].StartsWith("param:");
                if (exec.arguments.Count < 5 || !int.TryParse(exec.arguments[2], out var bookDayOffset)
                    || (!startFromParam && exec.arguments[3] != "next" && !int.TryParse(exec.arguments[3], out bookStart)) || !int.TryParse(exec.arguments[4], out var bookHours)) return false;
                if (startFromParam)
                {
                    if (!owner.Parameters.TryGetValue(exec.arguments[3].Substring(6), out var absStartParam)) return false;
                    int absStart = (int)absStartParam;
                    bookDayOffset = absStart / 24 - scr_System_Time.current.getAbsoluteDay();
                    bookStart = absStart % 24;
                }
                if (!TryResolveExecTargets(owner, exec.arguments[0], out var bookers))
                {
                    Debug.LogError($"SetRecreationBooking missing target scopeKey {exec.arguments[0]}");
                    return false;
                }
                string templateID = exec.arguments.Count >= 6 ? exec.arguments[5] : "";
                var flags = exec.arguments.Count >= 7 ? exec.arguments[6].Split('|') : new string[0];
                string onCancelled = exec.arguments.Count >= 8 ? exec.arguments[7] : "";
                // inviteKey: its first character is invited into the first session role they qualify for (no search for it)
                Character_Trainable bookInvitee = null;
                if (exec.arguments.Count >= 9 && exec.arguments[8] != "" && TryResolveExecTargets(owner, exec.arguments[8], out var bookInvitees))
                    bookInvitee = bookInvitees.Find(x => x != null);
                bool anyBooked = false;
                // Append-only argument: existing template/flags/event/invite positions stay unchanged.
                bool notifyBooking = exec.arguments.Count < 10 || !bool.TryParse(exec.arguments[9], out var parsedNotify) || parsedNotify;
                foreach (var c in bookers)
                {
                    if (c == null) continue;
                    anyBooked |= RecreationUtility.SetEventBooking(c, exec.arguments[1], bookDayOffset, bookStart, bookHours, templateID,
                        flags.Contains("wakeForIt"), flags.Contains("overrideWork"), onCancelled, owner.displayOverride,
                        flags.Contains("forbidCancel"), owner.CurrentEventID, flags.Contains("solo"), flags.Contains("host"), bookInvitee, notify: notifyBooking);
                }
                return anyBooked;
            }
            case Event.EventEntry.ExecutionType.CancelRecreationBooking:
            {
                if (exec.arguments.Count < 1) return false;
                if (!TryResolveExecTargets(owner, exec.arguments[0], out var cancellers))
                {
                    Debug.LogError($"CancelRecreationBooking missing target scopeKey {exec.arguments[0]}");
                    return false;
                }
                string cancelFaction = exec.arguments.Count >= 2 ? exec.arguments[1] : "";
                string cancelWhen = exec.arguments.Count >= 3 && exec.arguments[2] != "" ? exec.arguments[2] : "all";
                int cancelled = 0;
                foreach (var c in cancellers) if (c != null) cancelled += RecreationUtility.CancelBookings(c, cancelFaction, cancelWhen, owner.displayOverride);
                return cancelled > 0;
            }
            case Event.EventEntry.ExecutionType.ListCancellableBookings:
            {
                if (exec.arguments.Count < 3) return false;
                var cancelOptions = new List<Event.EventEntry.Options>();
                owner.StoredOptions[exec.arguments[0]] = cancelOptions;
                if (!TryResolveExecTargets(owner, exec.arguments[1], out var listHolders))
                {
                    Debug.LogError($"ListCancellableBookings missing target scopeKey {exec.arguments[1]}");
                    return true;
                }
                var listHolder = listHolders.Find(x => x != null);
                if (listHolder != null) cancelOptions.AddRange(RecreationUtility.BuildCancelOptions(listHolder, exec.arguments[2]));
                return true;
            }
            case Event.EventEntry.ExecutionType.AcceptBookingCancelRequest:
            {
                if (exec.arguments.Count < 3) return false;
                if (!TryResolveExecTargets(owner, exec.arguments[0], out var requestees) || !TryResolveExecTargets(owner, exec.arguments[1], out var askers)) return false;
                var requestee = requestees.Find(x => x != null);
                var asker = askers.Find(x => x != null);
                if (requestee == null || asker == null || !owner.Parameters.TryGetValue(exec.arguments[2], out var requestedStart)) return false;
                var requested = RecreationUtility.FindPendingBooking(requestee, (int)requestedStart);
                var requestRel = requested != null ? requestee.Relationships.FindRelationshipWith(asker) : null;
                return requestRel != null && requestRel.AcceptBookingCancelRequest(requested);
            }
            case Event.EventEntry.ExecutionType.ListAppointmentSlots:
            {
                if (exec.arguments.Count < 7 || !int.TryParse(exec.arguments[5], out var slotHours)) return false;
                var slotOptions = new List<Event.EventEntry.Options>();
                owner.StoredOptions[exec.arguments[0]] = slotOptions;
                if (!TryResolveExecTargets(owner, exec.arguments[1], out var slotBookers) || !TryResolveExecTargets(owner, exec.arguments[2], out var slotProviders))
                {
                    Debug.LogError($"ListAppointmentSlots missing target scopeKey {exec.arguments[1]} / {exec.arguments[2]}");
                    return true;
                }
                var slotBooker = slotBookers.Find(x => x != null);
                var slotProvider = slotProviders.Find(x => x != null);
                if (slotBooker != null && slotProvider != null)
                    slotOptions.AddRange(RecreationUtility.BuildAppointmentSlotOptions(slotBooker, slotProvider, exec.arguments[3], exec.arguments[4], slotHours, exec.arguments[6]));
                return true;
            }
            case Event.EventEntry.ExecutionType.CancelSelectedBooking:
            {
                if (exec.arguments.Count < 2) return false;
                if (!TryResolveExecTargets(owner, exec.arguments[0], out var selectedHolders)) return false;
                var selectedHolder = selectedHolders.Find(x => x != null);
                if (selectedHolder == null || !owner.Parameters.TryGetValue(exec.arguments[1], out var selectedStart)) return false;
                var selected = RecreationUtility.FindPendingBooking(selectedHolder, (int)selectedStart);
                if (!RecreationUtility.CancelByRequest(selectedHolder, selected, out var cancelledText)) return false;
                if (exec.arguments.Count >= 3 && exec.arguments[2] != "") owner.AppendStrings[exec.arguments[2]] = new List<string>() { cancelledText };
                return true;
            }
            case Event.EventEntry.ExecutionType.RemoveFromFaction:
            {
                if (exec.arguments.Count < 2) return false;
                bool leaveTempHome = exec.arguments[1] == "@tempHome";
                var namedFaction = leaveTempHome ? null : scr_System_CampaignManager.current.FindFactionByID(exec.arguments[1]);
                if (!leaveTempHome && namedFaction == null) return false;
                if (!TryResolveExecTargets(owner, exec.arguments[0], out var leavers))
                {
                    Debug.LogError($"RemoveFromFaction missing target scopeKey {exec.arguments[0]}");
                    return false;
                }
                string requiredType = exec.arguments.Count >= 3 ? exec.arguments[2] : "";
                foreach (var c in leavers)
                {
                    if (c == null) continue;
                    var leaveFaction = leaveTempHome ? c.FactionManager.Faction_Home_Temporary : namedFaction;
                    if (leaveFaction == null || !leaveFaction.isManagedChara(c.RefID)) continue;
                    if (requiredType != "" && !MemberType.Matches(leaveFaction.GetMemberType(c), requiredType)) continue;
                    if (c.FactionManager.WorkFactions.Contains(leaveFaction)) c.FactionManager.RemoveWorkFaction(leaveFaction.ID);
                    else if (c.FactionManager.Faction_Home_Temporary == leaveFaction) c.FactionManager.SetTempHomeFaction("", null);
                    else if (c.FactionManager.RecreationFactions.Contains(leaveFaction)) c.FactionManager.RemoveRecreationFaction(leaveFaction.ID);
                }
                return true;
            }
            case Event.EventEntry.ExecutionType.CheckRelationship:
                if (exec.arguments.Count >= 2 && exec.arguments[0] != exec.arguments[1])
                {
                    List<Character_Trainable> ca = null, cb = null;
                    if (exec.arguments[0] == "self") ca = new List<Character_Trainable>() { owner.Self };
                    else if (!owner.Targets.TryGetValue(exec.arguments[0], out ca))
                    {
                        Debug.LogError($"CheckRelationship missing taget scopeKey {exec.arguments[0]}");
                        return false;
                    }


                    if (exec.arguments[1] == "self") cb = new List<Character_Trainable>() { owner.Self };
                    else if (!owner.Targets.TryGetValue(exec.arguments[1], out cb))
                    {
                        Debug.LogError($"CheckRelationship missing taget scopeKey {exec.arguments[1]}");
                        return false;
                    }

                    if (scr_System_CentralControl.current.LogPrefs.DLog_Relationships) Debug.Log($"CheckRelationship between {exec.arguments[0]} and {exec.arguments[1]}");

                    foreach(var a in ca)
                    {
                        foreach (var b in cb) a.Relationships.FindRelationshipWith(b).PostUpdateCallback();
                    }

                }
                return false;
            case Event.EventEntry.ExecutionType.MindAlterCalmAndReduceBadwill:
            {
                if (exec.arguments == null || exec.arguments.Count < 3
                    || !float.TryParse(exec.arguments[2], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var badwillReduction)
                    || float.IsNaN(badwillReduction) || float.IsInfinity(badwillReduction)) return false;
                if (!TryResolveExecTargets(owner, exec.arguments[0], out var mindTargets) || mindTargets == null || mindTargets.Count == 0)
                    return false;
                TryResolveExecTargets(owner, exec.arguments[1], out var mindActivators);
                var mindActivator = mindActivators != null && mindActivators.Count > 0 ? mindActivators[0] : null;
                foreach (var t in mindTargets)
                    if (t != null) PermissionService.ApplyMindAlteration(t, mindActivator, badwillReduction);
                return true;
            }
            case Event.EventEntry.ExecutionType.RecoverStaminaAndEnergy:
            {
                if (exec.arguments == null || exec.arguments.Count < 1) return false;
                bool any = false;
                for (int i = 0; i < exec.arguments.Count; i++)
                {
                    if (!TryResolveExecTargets(owner, exec.arguments[i], out var healTargets) || healTargets == null) continue;
                    foreach (var t in healTargets)
                    {
                        if (t != null)
                        {
                            PermissionService.FullRecoverStaminaAndEnergy(t);
                            any = true;
                        }
                    }
                }
                return any;
            }
            case Event.EventEntry.ExecutionType.IncreaseRelationship:
            {
                if (exec.arguments == null || exec.arguments.Count != 4
                    || string.IsNullOrEmpty(exec.arguments[0]) || string.IsNullOrEmpty(exec.arguments[1])
                    || !Enum.TryParse<RelationshipScoreType>(exec.arguments[2], out var score)
                    || !Enum.IsDefined(typeof(RelationshipScoreType), score) || score == RelationshipScoreType.None
                    || !float.TryParse(exec.arguments[3], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var amount)
                    || float.IsNaN(amount) || float.IsInfinity(amount)) return false;

                if (!TryResolveExecTargets(owner, exec.arguments[0], out var fromTargets)
                    || !TryResolveExecTargets(owner, exec.arguments[1], out var toTargets)
                    || fromTargets == null || toTargets == null || fromTargets.Count == 0 || toTargets.Count == 0
                    || HasNullChara(fromTargets) || HasNullChara(toTargets)) return false;

                // first character per RefID, in list order (was GroupBy(RefID).First()), without copying the lists
                for (int f = 0; f < fromTargets.Count; f++)
                {
                    var from = fromTargets[f];
                    if (IndexOfRefID(fromTargets, from.RefID) != f) continue;
                    for (int t = 0; t < toTargets.Count; t++)
                    {
                        var to = toTargets[t];
                        if (IndexOfRefID(toTargets, to.RefID) != t || from.RefID == to.RefID) continue;
                        from.Relationships.IncreaseRelationshipWith(to.RefID, score, amount, owner.message.exp, silent: false);
                    }
                }
                return true;
            }
            case Event.EventEntry.ExecutionType.InitializeRelationshipsBetween:
                {
                    List<Character_Trainable> resolved = new List<Character_Trainable>();
                    foreach (var refKey in exec.arguments)
                    {
                        if (refKey == "self")
                        {
                            if (owner.Self != null) resolved.Add(owner.Self);
                        }
                        else if (owner.Targets.TryGetValue(refKey, out var list))
                        {
                            foreach (var c in list) if (c != null) resolved.Add(c);
                        }
                        // unresolved refKey: skip, no error - actor may simply be missing from this event instance
                    }
                    resolved = resolved.Distinct().ToList();

                    for (int i = 0; i < resolved.Count; i++)
                    {
                        for (int j = i + 1; j < resolved.Count; j++)
                        {
                            resolved[i].Relationships.FindRelationshipWith(resolved[j]);
                            resolved[j].Relationships.FindRelationshipWith(resolved[i]);
                        }
                    }
                }
                return true;
            case Event.EventEntry.ExecutionType.TransferItemByKey:
                if (exec.arguments.Count >= 4 && exec.arguments[2] != "" && int.TryParse(exec.arguments[3], out var transferCount) && transferCount > 0)
                {
                    I_IsJobGiver fromFaction = null, toFaction = null;

                    switch (exec.arguments[0])
                    {
                        case "self":
                            if (owner.Self != null)
                            {
                                fromFaction = owner.Self.FactionManager.CurrentActiveParty != null ? owner.Self.FactionManager.CurrentActiveParty : owner.Self.FactionManager.CurrentlyActiveFaction;
                                if (fromFaction == null) fromFaction = owner.Self.FactionManager.Faction_Home;
                            }
                            break;
                        default:
                            if (owner.Targets.ContainsKey(exec.arguments[0])) fromFaction = UtilityEX.GetActiveFactionFrom(owner.Targets[exec.arguments[0]]);
                            break;
                    }

                    switch (exec.arguments[1])
                    {
                        case "self":
                            if (owner.Self != null)
                            {
                                toFaction = owner.Self.FactionManager.CurrentActiveParty != null ? owner.Self.FactionManager.CurrentActiveParty : owner.Self.FactionManager.CurrentlyActiveFaction;
                                if (toFaction == null) toFaction = owner.Self.FactionManager.Faction_Home;
                            }
                            break;
                        default:
                            if (owner.Targets.ContainsKey(exec.arguments[1])) toFaction = UtilityEX.GetActiveFactionFrom(owner.Targets[exec.arguments[1]]);
                            break;
                    }

                    if (fromFaction == null || toFaction == null) return false;

                    // mirrors Manageable.TradeOrder.ProcessOrder: a nonplayer faction acts as an infinite
                    // source (fresh item instantiated) and sink (item just dumped, never really tracked) via the Recycler
                    FactionInventory recycler = scr_System_CampaignManager.current.Recycler;
                    FactionInventory source = fromFaction.isPlayerFaction ? fromFaction.Inventory : recycler;
                    FactionInventory target = toFaction.isPlayerFaction && toFaction != fromFaction ? toFaction.Inventory : recycler;

                    if (source != recycler && !source.HasRequiredItems(new ItemEntry(exec.arguments[2], "", transferCount, false), 1)) return false;

                    if (source == recycler) target.AddItem(WorldManager.Instantiate(exec.arguments[2], "", transferCount));
                    else target.AddItem(source.RemoveItem(exec.arguments[2], transferCount));

                    if (target != recycler && toFaction.Faction != null) toFaction.Faction.DailyReport.AddTradeRecord(exec.arguments[2], transferCount);
                    if (source != recycler && source != target && fromFaction.Faction != null) fromFaction.Faction.DailyReport.AddTradeRecord(exec.arguments[2], -transferCount);

                    var entryPrint = new ItemEntry(exec.arguments[2], "", transferCount, false).Print;

                    if (target != recycler)
                    {
                        var receiverText = source != recycler
                            ? LocalizeDictionary.QueryThenParse("event_transferItem_gainFrom").Replace("$entry$", entryPrint).Replace("$faction$", fromFaction.FactionDisplayName)
                            : LocalizeDictionary.QueryThenParse("event_transferItem_gain").Replace("$entry$", entryPrint);
                        if (toFaction.Faction != null) toFaction.Faction.DailyReport.AddMiscRecord(receiverText, new List<string>());
                    }

                    if (source != recycler && source != target)
                    {
                        var giverText = target != recycler
                            ? LocalizeDictionary.QueryThenParse("event_transferItem_giveTo").Replace("$entry$", entryPrint).Replace("$faction$", toFaction.FactionDisplayName)
                            : LocalizeDictionary.QueryThenParse("event_transferItem_loss").Replace("$entry$", entryPrint);
                        if (fromFaction.Faction != null) fromFaction.Faction.DailyReport.AddMiscRecord(giverText, new List<string>());
                    }

                    if (!owner.EntryResultsSilentActive && exec.arguments.Count >= 5 && bool.TryParse(exec.arguments[4], out var lg2) && lg2 && transferCount != 0)
                    {
                        // one screen message only, from a narrator perspective (unlike the per-faction report entries above)
                        string message = source != recycler && target != recycler
                            ? LocalizeDictionary.QueryThenParse("event_transferItem_screen_giveTo").Replace("$entry$", entryPrint).Replace("$fromFaction$", fromFaction.FactionDisplayName).Replace("$toFaction$", toFaction.FactionDisplayName)
                            : source == recycler
                                ? LocalizeDictionary.QueryThenParse("event_transferItem_screen_gain").Replace("$entry$", entryPrint).Replace("$toFaction$", toFaction.FactionDisplayName)
                                : LocalizeDictionary.QueryThenParse("event_transferItem_screen_loss").Replace("$entry$", entryPrint).Replace("$fromFaction$", fromFaction.FactionDisplayName);

                        if (owner.silent) { owner.SilentSink?.AddTooltip(message); return true; }
                        var desc = new DescriptionCollector(message, owner.Self == null || owner.Self.CurrentRoom == null ? VisibilityLevel.Global : VisibilityLevel.Roomwide);
                        owner.Self.CurrentRoom.NotifyDescCollect(desc, MessageCollect_Type.after);
                        var snap = owner.CurrentUISpec.Clone();
                        // animate:false -- see RevealFaction's identical comment: an immediate draw here can race a sibling
                        // Result's own Line text in the same synchronous batch and clear it before it's ever rendered.
                        var logOwner = owner;
                        scr_UpdateHandler.current.AddEventCallback(() => scr_System_CampaignManager.current.AddLog(desc, logOwner.Self, false, null, snap, logOwner.playerDuel));
                    }

                    return true;
                }
                return false;
            case Event.EventEntry.ExecutionType.TransferItemByFactionID:
                if (exec.arguments.Count >= 4 && exec.arguments[2] != "" && int.TryParse(exec.arguments[3], out var transferCount_byID) && transferCount_byID > 0)
                {
                    Manageable fromFactionID = scr_System_CampaignManager.current.FindFactionByID(exec.arguments[0]);
                    Manageable toFactionID = scr_System_CampaignManager.current.FindFactionByID(exec.arguments[1]);

                    if (fromFactionID == null || toFactionID == null) return false;

                    // mirrors Manageable.TradeOrder.ProcessOrder: a nonplayer faction acts as an infinite
                    // source (fresh item instantiated) and sink (item just dumped, never really tracked) via the Recycler
                    FactionInventory recycler = scr_System_CampaignManager.current.Recycler;
                    FactionInventory source = fromFactionID.isPlayerFaction ? fromFactionID.Inventory : recycler;
                    FactionInventory target = toFactionID.isPlayerFaction && toFactionID != fromFactionID ? toFactionID.Inventory : recycler;

                    if (source != recycler && !source.HasRequiredItems(new ItemEntry(exec.arguments[2], "", transferCount_byID, false), 1)) return false;

                    if (source == recycler) target.AddItem(WorldManager.Instantiate(exec.arguments[2], "", transferCount_byID));
                    else target.AddItem(source.RemoveItem(exec.arguments[2], transferCount_byID));

                    if (target != recycler) toFactionID.DailyReport.AddTradeRecord(exec.arguments[2], transferCount_byID);
                    if (source != recycler && source != target) fromFactionID.DailyReport.AddTradeRecord(exec.arguments[2], -transferCount_byID);

                    var entryPrint = new ItemEntry(exec.arguments[2], "", transferCount_byID, false).Print;

                    if (target != recycler)
                    {
                        var receiverText = source != recycler
                            ? LocalizeDictionary.QueryThenParse("event_transferItem_gainFrom").Replace("$entry$", entryPrint).Replace("$faction$", fromFactionID.FactionDisplayName)
                            : LocalizeDictionary.QueryThenParse("event_transferItem_gain").Replace("$entry$", entryPrint);
                        toFactionID.DailyReport.AddMiscRecord(receiverText, new List<string>());
                    }

                    if (source != recycler && source != target)
                    {
                        var giverText = target != recycler
                            ? LocalizeDictionary.QueryThenParse("event_transferItem_giveTo").Replace("$entry$", entryPrint).Replace("$faction$", toFactionID.FactionDisplayName)
                            : LocalizeDictionary.QueryThenParse("event_transferItem_loss").Replace("$entry$", entryPrint);
                        fromFactionID.DailyReport.AddMiscRecord(giverText, new List<string>());
                    }

                    if (!owner.EntryResultsSilentActive && exec.arguments.Count >= 5 && bool.TryParse(exec.arguments[4], out var lg2) && lg2)
                    {
                        // one screen message only, from a narrator perspective (unlike the per-faction report entries above)
                        // no owner.Self here, so there is no natural room to record into - log directly, visible to all
                        string message = source != recycler && target != recycler
                            ? LocalizeDictionary.QueryThenParse("event_transferItem_screen_giveTo").Replace("$entry$", entryPrint).Replace("$fromFaction$", fromFactionID.FactionDisplayName).Replace("$toFaction$", toFactionID.FactionDisplayName)
                            : source == recycler
                                ? LocalizeDictionary.QueryThenParse("event_transferItem_screen_gain").Replace("$entry$", entryPrint).Replace("$toFaction$", toFactionID.FactionDisplayName)
                                : LocalizeDictionary.QueryThenParse("event_transferItem_screen_loss").Replace("$entry$", entryPrint).Replace("$fromFaction$", fromFactionID.FactionDisplayName);

                        if (owner.silent) { owner.SilentSink?.AddTooltip(message); return true; }
                        var desc = new DescriptionCollector(message, owner.Self == null || owner.Self.CurrentRoom == null ? VisibilityLevel.Global : VisibilityLevel.Roomwide);
                        owner.Self.CurrentRoom.NotifyDescCollect(desc, MessageCollect_Type.after);
                        var snap = owner.CurrentUISpec.Clone();
                        // animate:false -- see RevealFaction's identical comment: an immediate draw here can race a sibling
                        // Result's own Line text in the same synchronous batch and clear it before it's ever rendered.
                        var logOwner = owner;
                        scr_UpdateHandler.current.AddEventCallback(() => scr_System_CampaignManager.current.AddLog(desc, logOwner.Self, false, null, snap, logOwner.playerDuel));
                    }

                    return true;
                }
                return false;
            case Event.EventEntry.ExecutionType.AddDebtObligation:
                // AddDebtObligation [borrowerFactionID] [lenderFactionID] [debtClassID] [currencyItemID] [principal]
                if (exec.arguments.Count >= 5 && exec.arguments[2] != "" && exec.arguments[3] != ""
                    && int.TryParse(exec.arguments[4], out var debtPrincipal))
                {
                    Manageable borrowerFaction = scr_System_CampaignManager.current.FindFactionByID(exec.arguments[0]);
                    Manageable lenderFaction = scr_System_CampaignManager.current.FindFactionByID(exec.arguments[1]);
                    if (borrowerFaction == null || lenderFaction == null || borrowerFaction.TradeManager == null) return false;

                    var principal = new ItemEntry(exec.arguments[3], "", debtPrincipal, false);
                    borrowerFaction.TradeManager.AddDebt(lenderFaction.ID, principal, exec.arguments[2]);
                    return true;
                }
                return false;
            case Event.EventEntry.ExecutionType.InitializeFaction:
                if (exec.arguments.Count >= 1 && exec.arguments[0] != "")
                {
                    if (scr_System_CampaignManager.current.FindFactionByID(exec.arguments[0]) != null) return true; // already initialized, no-op
                    if (scr_System_Serializer.current.GetByNameOrID_MapPlan(exec.arguments[0]) == null) return false;
                    scr_System_CampaignManager.current.Map.AddMapTemplate(exec.arguments[0]);
                    return true;
                }
                return false;
            case Event.EventEntry.ExecutionType.SetHomeFaction:
                if (exec.arguments.Count >= 3 && exec.arguments[1] != "" && exec.arguments[2] != "")
                {
                    List<Character_Trainable> homeTargets;
                    if (exec.arguments[0] == "self") homeTargets = new List<Character_Trainable>() { owner.Self };
                    else if (!owner.Targets.TryGetValue(exec.arguments[0], out homeTargets))
                    {
                        Debug.LogError($"SetHomeFaction missing target scopeKey {exec.arguments[0]}");
                        return false;
                    }

                    var homeFaction = scr_System_CampaignManager.current.FindFactionByID(exec.arguments[1]);
                    if (homeFaction == null) return false;
                    if (!FactionUtility.TryGetMemberType(exec.arguments[2], out var homeMemberType)) return false;

                    bool setAsTemp = exec.arguments.Count >= 4 && bool.TryParse(exec.arguments[3], out var setAsTempParsed) && setAsTempParsed;
                    bool overwriteExistingHome = exec.arguments.Count >= 5 && bool.TryParse(exec.arguments[4], out var owHomeParsed) && owHomeParsed;

                    foreach (var c in homeTargets)
                    {
                        if (c == null) continue;
                        if (homeFaction.isManagedChara(c.RefID) && !overwriteExistingHome) continue;

                        if (setAsTemp) c.FactionManager.SetTempHomeFaction(exec.arguments[1], homeMemberType);
                        else c.FactionManager.SetHomeFaction(exec.arguments[1], homeMemberType);
                    }
                    return true;
                }
                return false;
            case Event.EventEntry.ExecutionType.SetWorkFaction:
                if (exec.arguments.Count >= 3 && exec.arguments[1] != "" && exec.arguments[2] != "")
                {
                    if (!TryResolveExecTargets(owner, exec.arguments[0], out var workTargets))
                    {
                        Debug.LogError($"SetWorkFaction missing target scopeKey {exec.arguments[0]}");
                        return false;
                    }

                    var workFaction = scr_System_CampaignManager.current.FindFactionByID(exec.arguments[1]);
                    if (workFaction == null) return false;
                    if (!FactionUtility.TryGetMemberType(exec.arguments[2], out var workMemberType)) return false;

                    bool highPriority = exec.arguments.Count >= 4 && bool.TryParse(exec.arguments[3], out var hpParsed) && hpParsed;
                    bool overwriteExistingWork = exec.arguments.Count >= 5 && bool.TryParse(exec.arguments[4], out var owWorkParsed) && owWorkParsed;
                    // Optional dispatcher (e.g. "assign this employee to study at a school") - left blank,
                    // AddWorkFaction leaves no tracked source and Character_Factions.
                    // GetWorkFactionSourceOrDefault falls back to the character's own home faction.
                    Manageable sourceFaction = exec.arguments.Count >= 6 && exec.arguments[5] != ""
                        ? scr_System_CampaignManager.current.FindFactionByID(exec.arguments[5]) : null;

                    foreach (var c in workTargets)
                    {
                        if (c == null) continue;
                        if (!workFaction.isManagedChara(c.RefID) || overwriteExistingWork) c.FactionManager.AddWorkFaction(exec.arguments[1], workMemberType, true, sourceFaction);
                        if (highPriority) c.FactionManager.PrioritizeWorkFaction(exec.arguments[1]);
                    }
                    return true;
                }
                return false;
            case Event.EventEntry.ExecutionType.InterruptAP:
                if (exec.arguments.Count < 3)
                {
#if UNITY_EDITOR
                    if (debug) Debug.LogError("interruptAP does not have enough arguments");
#endif
                    return false;
                }
                else
                {
                    //Debug.Log("Executing InterruptAP");
                    //owner.Notify(EventStatus.reset);
                    List<ActionPackage> queryPackages;
                    //var packages = new List<ActionPackage>();
                    if (exec.arguments[0] == "self")
                    {
                        // interrupt self AP by arg[1]
#if UNITY_EDITOR
                        if (debug) Debug.Log($"Executing InterruptAP argument self, current self {(owner.Self == null ? "null" : owner.Self.FirstName)}");
#endif
                        var joblists = new List<Job>();
                        queryPackages = scr_System_CampaignManager.current.GetExistingPackages(owner.Self, true, true, true);
                        var apType = exec.arguments[2];
                        if (apType != "") queryPackages = queryPackages.FindAll(x => UtilityEX.MatchAPbyType(x, apType));
#if UNITY_EDITOR
                        if (debug) Debug.Log($"found relevant package {queryPackages.Count}");
#endif

                        foreach (var package in queryPackages)
                        {
                            package.DisablePackage();
                            if (!joblists.Contains(package.job)) joblists.Add(package.job);
                        }

                        if (bool.TryParse(exec.arguments[1], out bool autoExit) && autoExit)
                        {
                            foreach (var j in joblists)
                            {
                                if (j.GetExistingPackages(owner.Self, true, true, true, false).Count > 0) continue;
                                else if (!j.CanBeInterrupted) return false;
                                else
                                {
                                    owner.Self.ChangeCurrentJob(null);
                                    if (debug) Debug.Log($"{owner.Self.FirstName} job removed due to autoexit");
                                }
                            }
                        }

                        return true;
                    }
                    else
                    {
                        // interrupt target AP by arg[1]
                        if (!owner.Targets.ContainsKey(exec.arguments[0]))
                        {
                            Debug.LogError("error target scope error");
                            return false;
                        }
                        else
                        {
                            var apType = exec.arguments[2];
                            foreach (var chara in owner.Targets[exec.arguments[0]])
                            {
                                var joblists = new List<Job>();

                                queryPackages = scr_System_CampaignManager.current.GetExistingPackages(chara, true, true, true);
                                if (apType != "") queryPackages = queryPackages.FindAll(x => UtilityEX.MatchAPbyType(x, apType));
#if UNITY_EDITOR
                                if (debug) Debug.Log($"found relevant package {queryPackages.Count} on {chara.FirstName}");
#endif
                                foreach (var package in queryPackages)
                                {
                                    if (!joblists.Contains(package.job) && package.job.CanBeInterrupted) joblists.Add(package.job);
                                    package.DisablePackage();
                                }

                                if (bool.TryParse(exec.arguments[1], out bool autoExit) && autoExit)
                                {
                                    foreach (var j in joblists)
                                    {
                                        if (j.GetExistingPackages(chara, true, true, true, false).Count < 1)
                                        {
                                            chara.ChangeCurrentJob(null);
                                            if (debug) Debug.Log($"{chara.FirstName} job removed due to autoexit");
                                        }
                                    }
                                }
                            }
                            return true;
                        }
                    }
                }
            case Event.EventEntry.ExecutionType.WakeUp:
                owner.Self.WakeUp(true);
                return true;
            case Event.EventEntry.ExecutionType.GrantPermission:
            {
                if (exec.arguments == null || (exec.arguments.Count != 3 && exec.arguments.Count != 4)) return false;
                PermissionGrantType? grantType = null;
                // Request opts into the shared voluntary decision; ordinary Event grants remain explicit.
                var source = exec.arguments.Count == 4 && exec.arguments[3] == "Request"
                    ? PermissionGrantSource.Request : PermissionGrantSource.Event;
                if (exec.arguments.Count == 4 && source != PermissionGrantSource.Request)
                {
                    if (!Enum.TryParse<PermissionGrantType>(exec.arguments[3], out var parsedType)
                        || !Enum.IsDefined(typeof(PermissionGrantType), parsedType)) return false;
                    grantType = parsedType;
                }
                if (!TryResolvePermissionPairs(owner, exec, out var pairs)) return false;
                bool allValid = true;
                bool anyTemporary = false;
                foreach (var pair in pairs)
                {
                    var stored = PermissionService.ResolveGrantType(PermissionService.Query(pair.Key, pair.Value, exec.arguments[2]), source, grantType);
                    anyTemporary |= stored == PermissionGrantType.Temporary;
                    allValid = PermissionService.TryGrant(pair.Key, pair.Value, exec.arguments[2], source, out _, grantType) && allValid;
                }
                // $permission_grant_type$ of the [id]_Granted kojo's consent line fetched after this (StoreKojoAppendStrings)
                owner.AppendStrings["permission_grant_type"] = new List<string>()
                    { PermissionService.GrantTypeLabel(anyTemporary ? PermissionGrantType.Temporary : PermissionGrantType.Normal) };
                return allValid;
            }
            case Event.EventEntry.ExecutionType.RevokePermission:
            {
                if (exec.arguments == null || exec.arguments.Count != 3) return false;
                if (!TryResolvePermissionPairs(owner, exec, out var pairs)) return false;
                bool allValid = true;
                foreach (var pair in pairs)
                    allValid = PermissionService.TryRevoke(pair.Key, pair.Value, exec.arguments[2], out _) && allValid;
                return allValid;
            }
            case Event.EventEntry.ExecutionType.CompareAppendNumber:
                {
                    if (exec.arguments == null || exec.arguments.Count != 3
                        || string.IsNullOrEmpty(exec.arguments[0])
                        || owner.AppendStrings == null
                        || !owner.AppendStrings.TryGetValue(exec.arguments[0], out var numberStrings)
                        || numberStrings == null || numberStrings.Count != 1
                        || !double.TryParse(numberStrings[0], System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out var appendNumber)
                        || double.IsNaN(appendNumber) || double.IsInfinity(appendNumber)
                        || !double.TryParse(exec.arguments[2], System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out var comparisonNumber)
                        || double.IsNaN(comparisonNumber) || double.IsInfinity(comparisonNumber)) return false;

                    switch (exec.arguments[1])
                    {
                        case "eq": return appendNumber == comparisonNumber;
                        case "ne": return appendNumber != comparisonNumber;
                        case "gt": return appendNumber > comparisonNumber;
                        case "gte": return appendNumber >= comparisonNumber;
                        case "lt": return appendNumber < comparisonNumber;
                        case "lte": return appendNumber <= comparisonNumber;
                        default: return false;
                    }
                }
            case Event.EventEntry.ExecutionType.ExistAppendStrings:
                var appendStrID = exec.arguments.Count >= 1 ? exec.arguments[0] : "";
                if (appendStrID == "")
                {
                    Debug.Log($"cannot find key ExistAppendStrings");
                    return false;
                }
                else
                {
                    if (owner.AppendStrings.ContainsKey(appendStrID))
                    {
                       // Debug.Log($"found key ExistAppendStrings {appendStrID}");
                        return true;
                    }
                    else
                    {
                        // a missing key is the normal "false" outcome of this branch check, not an error
                        if (debug) Debug.Log($"cannot find ExistAppendStrings {appendStrID} in {owner.Name}");
                        return false;
                    }
                }
            case Event.EventEntry.ExecutionType.ExistCallbackID:
                var execKeyID = exec.arguments.Count >= 1 ? exec.arguments[0] : "";
                if (!owner.FunctionCalls.ContainsKey(execKeyID) || owner.FunctionCalls[execKeyID].Count < 1) return false;
                else return true;
            case Event.EventEntry.ExecutionType.ExecuteCallback:
                if (exec.arguments.Count >= 1)
                {
                    var execKey = exec.arguments[0];
                    if (!owner.FunctionCalls.ContainsKey(execKey)) return false;
                    else if (owner.FunctionCalls[execKey].Count < 1) return false;
                    else
                    {
                        foreach (var callback in owner.FunctionCalls[execKey]) callback.Invoke();
                        return true;
                    }
                }
                else return false;
            case Event.EventEntry.ExecutionType.ExecuteCallbackPermissive:
                if (exec.arguments.Count >= 1)
                {
                    var execKey = exec.arguments[0];
                    if (!owner.FunctionCalls.ContainsKey(execKey)) return true;
                    else if (owner.FunctionCalls[execKey].Count < 1) return true;
                    else
                    {
                        foreach (var callback in owner.FunctionCalls[execKey]) callback.Invoke();
                        return true;
                    }
                }
                else return false;                
            case Event.EventEntry.ExecutionType.FlushLogs:
                if (owner.EntryResultsSilentActive) return true;
                scr_UpdateHandler.current.FlushCollectedLogs(true, false);
                return true;
            case Event.EventEntry.ExecutionType.FlushAppendStrings:
                if (exec.arguments.Count >= 2)
                {
                    if (owner.AppendStrings.TryGetValue(exec.arguments[0], out var list) && bool.TryParse(exec.arguments[1], out var visibletoall))
                    {
                        if (owner.EntryResultsSilentActive) return true;
                        var desc = new DescriptionCollector(String.Join("\n", list));
                        desc.autoAnimate = true;
                        if (visibletoall)
                        {
                            // dont do anything
                        }
                        else
                        {
                            // restrict visibility
                            if (owner.Self != null) desc.relevantActors.Add(owner.Self.RefID);
                            foreach (var target in owner.Targets)
                            {
                                foreach (var cs in target.Value)
                                {
                                    desc.relevantActors.Add(cs.RefID);
                                }
                            }
                            Utility.DistinctInPlace(desc.relevantActors);
                        }
                        if (owner.silent)
                        {
                            owner.SilentSink?.AddLine(desc.message);
                            return true;
                        }
                        if (owner.Self != null) owner.Self.CurrentRoom.NotifyDescCollect(desc);

                        // same gate as EventEntry_Line: room recorders above still get the message, but the
                        // player's log only does if owner.Self is visible to them (Self's room)
                        if (!owner.isVisible) return true;

                        var snap = owner.CurrentUISpec.Clone();
                        var perspective = owner.playerDuel ? null : owner.Self;
                        if (desc.VisibleTo(perspective))
                            owner.QueueEventHeader(desc.DirectlyRelated(perspective) ? desc.message : desc.message_excludeRelated);
                        // animate:false -- see RevealFaction's identical comment: an immediate draw here can race a sibling
                        // Result's own Line text in the same synchronous batch and clear it before it's ever rendered.
                        var logOwner = owner;
                        scr_UpdateHandler.current.AddEventCallback(() => scr_System_CampaignManager.current.AddLog(desc, logOwner.Self, false, null, snap, logOwner.playerDuel));

                        return true;
                    }
                }
                return false;
            case Event.EventEntry.ExecutionType.LeaveRoom:
                if (owner.Self == null) return false;

                // asked by someone sharing the same vision-blocking divider (RequestLeaveUtility PrivateAction): leaves the
                // divider, not the room
                if (owner.Self.IsInBlockingDivider && owner.Targets.TryGetValue("requestFrom", out var dividerRequesters))
                {
                    int selfScope = owner.Self.ScopeRef;
                    foreach (var requester in dividerRequesters)
                    {
                        if (requester == null || requester.ScopeRef != selfScope) continue;
                        return FurnitureOccupancyUtility.Leave(owner.Self, OccupancyReason.LeaveCommand);
                    }
                }

                var currentRoom = scr_System_CampaignManager.current.Map.FindRoomByChara(owner.Self.RefID);
                if (currentRoom == null) return false;
                if (currentRoom.FactionOwner.MainExit == null) return false;

                var path = scr_System_CampaignManager.current.Map.Findpath(owner.Self.RefID, currentRoom.FactionOwner.MainExit.RefID, currentRoom.RefID);
                var oneStepExit = path == null || path.Count() < 1 ? -1 : path.First().Target;
                if (oneStepExit == -1) return false;
#if UNITY_EDITOR
                if (debug)
                {
                    var targetRoom = scr_System_CampaignManager.current.Map.GetRoomByRef(oneStepExit);
                    var fromNames = "";
                    if (owner.Targets.TryGetValue("requestFrom", out var requestFrom2))
                    {
                        foreach (var i in requestFrom2) fromNames += $"{i.FirstName} ";
                    }
                    Debug.Log($"Execute LeaveRoom, [{owner.Self.FirstName}] one step exit from [{currentRoom.DisplayName}] to [{targetRoom.DisplayNameShort}], requested by [{fromNames}]");
                }
#endif
                scr_System_CampaignManager.current.MoveCharacterTo(owner.Self, oneStepExit);

                return true;
            case Event.EventEntry.ExecutionType.StartCombat:
                if (exec.arguments.Count >= 3)
                {
                    TeamComposition teamA = new TeamComposition();
                    if (owner.Targets.ContainsKey("teamA_frontline")) foreach (var i in owner.Targets["teamA_frontline"]) teamA.frontline.Add(i.RefID);
                    if (owner.Targets.ContainsKey("teamA_backline")) foreach (var i in owner.Targets["teamA_backline"]) teamA.support.Add(i.RefID);

                    TeamComposition teamB = new TeamComposition();
                    if (owner.Targets.ContainsKey("teamB_frontline")) foreach (var i in owner.Targets["teamB_frontline"]) teamB.frontline.Add(i.RefID);
                    if (owner.Targets.ContainsKey("teamB_backline")) foreach (var i in owner.Targets["teamB_backline"]) teamB.support.Add(i.RefID);

                    if (teamA.Actors.Count > 0 && teamB.Actors.Count > 0)
                    {
                        scr_System_CampaignManager.current.StartCombat(teamA, teamB, exec.arguments[0], exec.arguments[1], exec.arguments[2], owner, owner.Self == scr_System_CampaignManager.current.Player);
                        return true;
                    }
                }
                return false;
            case Event.EventEntry.ExecutionType.PrepareForSleep:
                if (exec.arguments.Count < 1 || !TryResolveExecTargets(owner, exec.arguments[0], out var sleepTargets)
                    || sleepTargets == null) return false;
                var changedSleepTargets = new List<Character_Trainable>();
                foreach (var c in sleepTargets.Distinct().ToList())
                {
                    if (c?.Body == null || c.Stats.isConsciousnessUnconscious) continue;
                    var before = new Dictionary<int, Item_Instance>();
                    foreach (var id in c.EquippedItemRefs)
                        if (!before.ContainsKey(id)) before[id] = c.Body.ResolveEquip(id);
                    if (c == scr_System_CampaignManager.current.Player)
                    {
                        if (!scr_System_CentralControl.current.isSafeMode)
                        {
                            c.Undress(BodyEquipLayer.Outer, Revealing.Erotic, true, false);
                            c.Undress(BodyEquipLayer.Inner, Revealing.Erotic, true, false);
                        }
                    }
                    else c.Wardrobe?.PrepareForSleep();
                    var afterIds = new HashSet<int>(c.EquippedItemRefs);
                    if (before.Count != afterIds.Count
                        || afterIds.Any(id => !before.TryGetValue(id, out var item) || !ReferenceEquals(item, c.Body.ResolveEquip(id))))
                        changedSleepTargets.Add(c);
                }
                if (exec.arguments.Count >= 2) owner.Targets[exec.arguments[1]] = changedSleepTargets;
                return changedSleepTargets.Count > 0;
            case Event.EventEntry.ExecutionType.Undress:
                if (exec.arguments.Count >= 4)
                {
                    bool requireChange = false;
                    if (exec.arguments.Count >= 5 && !bool.TryParse(exec.arguments[4], out requireChange)) return false;
                    if (TryResolveExecTargets(owner, exec.arguments[0], out var tgts) && tgts != null
                        && Enum.TryParse< BodyEquipLayer>(exec.arguments[1], out var layer) 
                        && Enum.TryParse< Revealing >( exec.arguments[2], out var reveal)
                        && bool.TryParse(exec.arguments[3], out var armor))
                    {
                        bool removed = false;
                        foreach (var c in tgts)
                        {
                            if (c == null) continue;
                            var before = requireChange ? new List<int>(c.EquippedItemRefs) : null;
                            c.Undress(layer, reveal, armor);
                            if (requireChange && before.Any(id => !c.EquippedItemRefs.Contains(id))) removed = true;
                        }
                        return !requireChange || removed;
                    }
                }
                return false;
            case Event.EventEntry.ExecutionType.AddCooldown:
                if (exec.arguments.Count >= 3)
                {
                    var cooldownEventDef = scr_System_Serializer.current.GetEventByID(exec.arguments[0]);
                    if (cooldownEventDef == null) return false;

                    Character_Trainable cdSelf = exec.arguments[1] == "self" ? owner.Self
                        : owner.Targets.TryGetValue(exec.arguments[1], out var cdSelfList) && cdSelfList.Count > 0 ? cdSelfList[0]
                        : null;

                    List<Character_Trainable> cdTargets = exec.arguments[2] == "self" ? (owner.Self != null ? new List<Character_Trainable>() { owner.Self } : new List<Character_Trainable>())
                        : owner.Targets.TryGetValue(exec.arguments[2], out var cdTargetList) ? cdTargetList
                        : new List<Character_Trainable>();

                    int cdTime = exec.arguments.Count >= 4 && int.TryParse(exec.arguments[3], out var cdOverride) ? cdOverride : -1;
                    scr_UpdateHandler.current.EventHandler.AddCooldown(cooldownEventDef, cdSelf, cdTargets, cdTime);
                    return true;
                }
                return false;
            case Event.EventEntry.ExecutionType.FlushMessageExpAll:
                if (owner.EntryResultsSilentActive) return true;
                owner.FlushAPExperienceBatch();
                if (true)
                {
                    bool wipeClimax = false;
                    if (exec.arguments.Count >= 1 && bool.TryParse(exec.arguments[0], out wipeClimax))
                    {

                    }

                    var relActors = owner.RelevantActors;
                    owner.message.FinalizeEXP(relActors, out var desc, !wipeClimax, !wipeClimax, true);

                    if (owner.silent)
                    {
                        if (desc != null) owner.message.messages_exp.Add(desc);
                        owner.SilentSink?.Capture(owner.message.messages_exp);
                        owner.message.messages_exp.Clear();
                        return true;
                    }

                    if (desc != null)
                    {
                        if (owner.Self != null && owner.Self.CurrentRoom != null) owner.Self.CurrentRoom.NotifyDescCollect(desc, MessageCollect_Type.exp);
                        owner.message.messages_exp.Add(desc);
                    }

                    // AP collection can finalize EXP before this executor runs, just as in FlushMessageAll.
                    var snap = owner.CurrentUISpec.Clone();
                    var logOwner = owner;
                    foreach (var message in owner.message.messages_exp)
                    {
                        owner.ObserveExperience(message);
                        if (owner.isVisible)
                        {
                            scr_UpdateHandler.current.AddEventCallback(() => {
                                scr_System_CampaignManager.current.AddLog(message, logOwner.Self, true, null, snap, logOwner.playerDuel);
                            });
                        }
                    }
                    owner.message.messages_exp.Clear();
                }
                return true;
            case Event.EventEntry.ExecutionType.FlushMessageAll:
                if (owner.EntryResultsSilentActive) return true;
                if (exec.arguments != null && exec.arguments.Count > 0)
                {
                    var keep = ParseMessageCollectSections(exec.arguments);
                    owner.message.FilterSections(keep);
                    if ((keep & MessageCollectSections.Exp) != 0)
                    {
                        owner.FlushAPExperienceBatch();
                        owner.message.FinalizeEXP(owner.RelevantActors, out var expDesc);
                        if (expDesc != null)
                        {
                            if (owner.Self?.CurrentRoom != null) owner.Self.CurrentRoom.NotifyDescCollect(expDesc, MessageCollect_Type.exp);
                            owner.message.messages_exp.Add(expDesc);
                        }
                    }
                }
                if (owner.silent) owner.SilentSink?.Capture(owner.message);
                else owner.FlushCollectLogsWithExperience(owner.message, owner.Self, owner.CurrentUISpec.Clone());
                return true;
            case Event.EventEntry.ExecutionType.ExecuteSexAPOnSingleCharaTillClimax:
            case Event.EventEntry.ExecutionType.ExecuteAPOnSingleChara:
                return ExecuteAPOnSingleChara(owner, exec);
            case Event.EventEntry.ExecutionType.ExecuteAPOnFurniture:
                // randomly match doer and receiver, register doer to receiver characom, and add targetcomID

                return false;

            case Event.EventEntry.ExecutionType.RemoveSelfKojoVariable:
                if (exec.arguments.Count >= 3)
                {
                    if (exec.arguments[2].Length > 0 && bool.TryParse(exec.arguments[1], out var isdaily))
                    {
                        List<Character_Trainable> tgts = new List<Character_Trainable>();

                        if (exec.arguments[0] == "self" && owner.Self != null) tgts.Add(owner.Self);
                        else if (owner.Targets.TryGetValue(exec.arguments[0], out tgts))
                        {

                        }
                        else return false;

                        foreach (var c in tgts)
                        {
                            if (c == null) continue;
                            var rel = c.Relationships.FindRelationshipWith(c);
                            if (rel == null) continue;
                            if (c.Relationships.RemoveKojoVariable(isdaily, rel, exec.arguments[2], out var val))
                            {
                                owner.AppendStrings.Add($"{exec.arguments[0]}.{exec.arguments[2]}", new List<string>() { $"{val}" });
                            }
                        }

                        return true;
                    }
                }
                return false;
            case Event.EventEntry.ExecutionType.ModSelfKojoVariable:
                if (exec.arguments.Count >= 4)
                {
                    if (exec.arguments[2].Length > 0 && bool.TryParse(exec.arguments[1], out var isdaily) && TryResolveKojoValueArgument(owner, exec, exec.arguments[3], out var val))
                    {
                        List<Character_Trainable> tgts = new List<Character_Trainable>();

                        if (exec.arguments[0] == "self" && owner.Self != null) tgts.Add(owner.Self);
                        else if (owner.Targets.TryGetValue(exec.arguments[0], out tgts))
                        {

                        }
                        else return false;

                        foreach (var c in tgts)
                        {
                            if (c == null) continue;
                            var rel = c.Relationships.FindRelationshipWith(c);
                            if (rel == null) continue;
                            c.Relationships.ModKojoVariable(isdaily, rel, exec.arguments[2], val);
                        }

                        return true;
                    }
                }
                return false;
            case Event.EventEntry.ExecutionType.SetSelfKojoVariable:
                if (exec.arguments.Count >= 4)
                {
                    if (exec.arguments[2].Length > 0 && bool.TryParse(exec.arguments[1], out var isdaily) && TryResolveKojoValueArgument(owner, exec, exec.arguments[3], out var val))
                    {
                        List<Character_Trainable> tgts = new List<Character_Trainable>();

                        if (exec.arguments[0] == "self" && owner.Self != null) tgts.Add(owner.Self);
                        else if (owner.Targets.TryGetValue(exec.arguments[0], out tgts))
                        {

                        }
                        else return false;

                        foreach (var c in tgts)
                        {
                            if (c == null) continue;
                            var rel = c.Relationships.FindRelationshipWith(c);
                            if (rel == null) continue;
                            c.Relationships.SetKojoVariable(isdaily, rel, exec.arguments[2], val);
                        }

                        return true;
                    }
                }
                return false;
            case Event.EventEntry.ExecutionType.RemoveRelKojoVariable:
                /// [selfkey, targetKey, isdaily, stringkey]
                if (exec.arguments.Count >= 4)
                {
                    if (exec.arguments[3].Length > 0 && bool.TryParse(exec.arguments[2], out var isdaily))
                    {
                        List<Character_Trainable> from = new List<Character_Trainable>();
                        List<Character_Trainable> to = new List<Character_Trainable>();

                        if (exec.arguments[0] == "self" && owner.Self != null) from.Add(owner.Self);
                        else if (owner.Targets.TryGetValue(exec.arguments[0], out from))
                        {

                        }
                        else return false;

                        if (exec.arguments[1] == "self" && owner.Self != null) to.Add(owner.Self);
                        else if (owner.Targets.TryGetValue(exec.arguments[1], out to))
                        {

                        }
                        else return false;

                        foreach (var c1 in from)
                        {
                            if (c1 == null) continue;

                            foreach (var c2 in to)
                            {
                                if (c2 == null) continue;

                                var rel = c1.Relationships.FindRelationshipWith(c2);
                                if (rel == null) continue;
                                if (c1.Relationships.RemoveKojoVariable(isdaily, rel, exec.arguments[3], out var val))
                                {
                                    owner.AppendStrings.Add($"{exec.arguments[0]}.{exec.arguments[3]}", new List<string>() { $"{val}" });
                                }
                            }
                        }
                        return true;
                    }
                }
                return false;

            case Event.EventEntry.ExecutionType.SetRelKojoVariable:
                /// [selfkey, targetKey, isdaily, stringkey, value]
                if (exec.arguments.Count >= 5)
                {
                    if (exec.arguments[3].Length > 0 && bool.TryParse(exec.arguments[2], out var isdaily) && int.TryParse(exec.arguments[4], out var val))
                    {
                        List<Character_Trainable> from = new List<Character_Trainable>();
                        List<Character_Trainable> to = new List<Character_Trainable>();

                        if (exec.arguments[0] == "self" && owner.Self != null) from.Add(owner.Self);
                        else if (owner.Targets.TryGetValue(exec.arguments[0], out from))
                        {

                        }
                        else return false;

                        if (exec.arguments[1] == "self" && owner.Self != null) to.Add(owner.Self);
                        else if (owner.Targets.TryGetValue(exec.arguments[1], out to))
                        {

                        }
                        else return false;

                        foreach (var c1 in from)
                        {
                            if (c1 == null) continue;

                            foreach (var c2 in to)
                            {
                                if (c2 == null) continue;

                                var rel = c1.Relationships.FindRelationshipWith(c2);
                                if (rel == null) continue;
                                c1.Relationships.SetKojoVariable(isdaily, rel, exec.arguments[3], val);
                            }
                        }
                        return true;
                    }
                }
                return false;
            case Event.EventEntry.ExecutionType.BindQuestTarget:
                /// [questID, questRefKey, sourceEventKey ("self" or event target refKey), optional mode ("replace" default | "append")]
                if (exec.arguments.Count >= 3)
                {
                    var questID = exec.arguments[0];
                    var questRefKey = exec.arguments[1];
                    var sourceKey = exec.arguments[2];
                    bool append = exec.arguments.Count >= 4 && string.Equals(exec.arguments[3], "append", StringComparison.OrdinalIgnoreCase);

                    if (!string.IsNullOrEmpty(questID) && !string.IsNullOrEmpty(questRefKey))
                    {
                        var sourceCharas = new List<Character_Trainable>();
                        if (sourceKey == "self" && owner.Self != null) sourceCharas.Add(owner.Self);
                        else if (owner.Targets.TryGetValue(sourceKey, out var found) && found != null) sourceCharas.AddRange(found);
                        else return false;

                        var ids = new List<int>(sourceCharas.Count);
                        for (int i = 0; i < sourceCharas.Count; i++)
                        {
                            if (sourceCharas[i] != null && !ids.Contains(sourceCharas[i].RefID)) ids.Add(sourceCharas[i].RefID);
                        }
                        if (ids.Count == 0) return false;

                        scr_System_CampaignManager.current?.QuestStates.SetTargets(questID, questRefKey, ids, append);
                        QuestOverrideService.NotifyQuestTargetsChanged(questID);
                        return true;
                    }
                }
                return false;
            case Event.EventEntry.ExecutionType.ClearQuestTarget:
                /// [questID, optional questRefKey (empty = clear all saved targets for questID)]
                if (exec.arguments.Count >= 1 && !string.IsNullOrEmpty(exec.arguments[0]))
                {
                    var questID = exec.arguments[0];
                    var questRefKey = exec.arguments.Count >= 2 ? exec.arguments[1] : null;
                    scr_System_CampaignManager.current?.QuestStates.ClearTargets(questID, questRefKey);
                    QuestOverrideService.NotifyQuestTargetsChanged(questID);
                    return true;
                }
                return false;
            case Event.EventEntry.ExecutionType.ModRelKojoVariable:
                /// [selfkey, targetKey, isdaily, stringkey, value]
                if (exec.arguments.Count >= 5)
                {
                    if (exec.arguments[3].Length > 0 && bool.TryParse(exec.arguments[2], out var isdaily) && int.TryParse(exec.arguments[4], out var val))
                    {
                        List<Character_Trainable> from = new List<Character_Trainable>();
                        List<Character_Trainable> to = new List<Character_Trainable>();

                        if (exec.arguments[0] == "self" && owner.Self != null) from.Add(owner.Self);
                        else if (owner.Targets.TryGetValue(exec.arguments[0], out from))
                        {

                        }
                        else return false;

                        if (exec.arguments[1] == "self" && owner.Self != null) to.Add(owner.Self);
                        else if (owner.Targets.TryGetValue(exec.arguments[1], out to))
                        {

                        }
                        else return false;

                        foreach (var c1 in from)
                        {
                            if (c1 == null) continue;

                            foreach(var c2 in to)
                            {
                                if (c2 == null) continue;

                                var rel = c1.Relationships.FindRelationshipWith(c2);
                                if (rel == null) continue;
                                c1.Relationships.ModKojoVariable(isdaily, rel, exec.arguments[3], val);
                            }
                        }
                        return true;
                    }
                }
                return false;
            case Event.EventEntry.ExecutionType.StartSexJobInParty:
                if (SleepSexUtility.IsRequiredPlayerSkip(owner)) return false;
                if (exec.arguments.Count >= 8)
                {
                    List<Character_Trainable> rapists = null, victims = null;
                    if (owner.Targets.TryGetValue(exec.arguments[1], out victims) && owner.Targets.TryGetValue(exec.arguments[2], out var locations) && int.TryParse(exec.arguments[3], out var duration))
                    {
                        owner.Targets.TryGetValue(exec.arguments[0], out rapists);
                        rapists = rapists ?? new List<Character_Trainable>();
                        if (victims == null || victims.Count == 0 || HasNullChara(victims)
                            || HasNullChara(rapists) || locations == null || locations.Count == 0
                            || HasNullChara(locations))
                        {
                            Debug.LogWarning("StartSexJobInParty: missing participants or location actors.");
                            return false;
                        }
                        // own copies (the job keeps them), deduplicated - never the owner's target lists
                        victims = new List<Character_Trainable>(victims);
                        Utility.DistinctInPlace(victims);
                        rapists = new List<Character_Trainable>(rapists);
                        Utility.DistinctInPlace(rapists);

                        List<string> namesa = new List<string>(), namesb = new List<string>();
                        foreach (var i in victims) namesa.Add(i.CallName);
                        foreach (var i in rapists) namesb.Add(i.CallName);
                        if (scr_System_CentralControl.current.LogPrefs.DLog_Training) Debug.Log($"StartSexJobInParty between [{String.Join(" ",namesa)}] and [{String.Join(" ", namesb)}]");

                        var f = UtilityEX.GetActiveFactionFrom(locations) as Manageable_Party;
                        var campaign = scr_System_CampaignManager.current;
                        var actualRoom = f?.Room;
                        if (actualRoom == null || !ReferenceEquals(campaign.Map.GetRoomByRef(actualRoom.RefID), actualRoom))
                        {
                            Debug.LogWarning("StartSexJobInParty: missing or invalid party room.");
                            return false;
                        }
                        var j = campaign.FindSexJobInRoom(actualRoom);
                        foreach (var i in victims)
                        {
                            if (i.FactionManager.CurrentActiveParty != null ) i.FactionManager.CurrentActiveParty.NotifyCharaKidnapped(i, f, false);
                        }

                        List<string> restrictTags = new List<string>(exec.arguments[4].Split("|", StringSplitOptions.RemoveEmptyEntries));

                        // Same-room movement can reset an incumbent's job and active packages.
                        // victims, then rapists not already moved as a victim (both lists are distinct already)
                        for (int i = 0; i < victims.Count + rapists.Count; i++)
                        {
                            var c = i < victims.Count ? victims[i] : rapists[i - victims.Count];
                            if (i >= victims.Count && victims.Contains(c)) continue;
                            if (campaign.Map.FindRoomByChara(c.RefID)?.RefID != actualRoom.RefID)
                                campaign.MoveCharacterTo(c, actualRoom);
                        }

                        // Movement/party notifications may end the previously resolved scene.
                        if (j == null || j.IsEnded) j = campaign.FindSexJobInRoom(actualRoom);
                        var rapistRefs = new List<int>(rapists.Count);
                        foreach (var c in rapists) rapistRefs.Add(c.RefID);
                        var victimRefs = new List<int>(victims.Count);
                        foreach (var c in victims) victimRefs.Add(c.RefID);
                        string description = "";

                        var lastMessage = exec.arguments[7] == "" ? "" : LocalizeDictionary.QueryThenParse(exec.arguments[7]);
                        if (lastMessage != "" && owner.AppendStrings.TryGetValue(lastMessage, out var values))
                        {
                            var concat = String.Join("\n", values);
                            if (!exec.arguments[7].Contains("_noJobResultLogging")) 
                            {
                                f.Job.AddResult(LocalizeDictionary.QueryThenParse(concat), new List<string>(), victims);
                            }
                            description = LocalizeDictionary.QueryThenParse(concat).Replace("$names$", "");
                        }

                        if (j == null)
                        {
                            j = new Job_Sex_Group(rapists, victims, actualRoom, true, restrictTags);
                            j.restrictDuration = duration;
                            j.onJobEndEventID = exec.arguments[5];
                            j.onJobEndEventLabel = exec.arguments[6];
                            j.jobDescriptionOverride = description;
                            if (campaign.Register(j) >= 0) return true;

                            // A scene registered during setup wins; authored events join it instead.
                            j = campaign.FindSexJobInRoom(actualRoom);
                            if (j == null)
                            {
                                Debug.LogWarning("StartSexJobInParty: could not register a job in the party room.");
                                return false;
                            }
                        }

                        j.AddAuthoredParticipants(rapistRefs, victimRefs);
                        if (j.restrictDuration >= 0 && duration >= 0)
                            j.restrictDuration = Math.Max(j.restrictDuration, duration);
                        if (string.IsNullOrEmpty(j.onJobEndEventID))
                        {
                            j.onJobEndEventID = exec.arguments[5];
                            if (string.IsNullOrEmpty(j.onJobEndEventLabel)) j.onJobEndEventLabel = exec.arguments[6];
                        }
                        if (string.IsNullOrEmpty(j.jobDescriptionOverride)) j.jobDescriptionOverride = description;
                        return true;
                    }
                    else return false;
                }
                else return false;
            case Event.EventEntry.ExecutionType.PartyMIA:
            case Event.EventEntry.ExecutionType.CharaMIA:
            case Event.EventEntry.ExecutionType.PartyMIAWithFeatures:
            case Event.EventEntry.ExecutionType.CharaMIAWithFeatures:
            case Event.EventEntry.ExecutionType.PartyMIAWithReplacedFeatures:
            case Event.EventEntry.ExecutionType.CharaMIAWithReplacedFeatures:
                // CharaMIA: same path - a victim without any party resolves victimsFaction to a non-party faction, so a new
                // party is created and Kidnap runs with victimsFaction null (no source party)
                if (exec.arguments.Count >= 5)
                {
                    Manageable kidnapFaction = scr_System_CampaignManager.current.FindFactionByID(exec.arguments[1]);
                    if (kidnapFaction == null) return false;
                    // missing expedition (e.g. an nsfw def skipped in safe mode): fail before a party is created, so a branch
                    // option falls through to its next option
                    var expeditionDef = Expeditions.ExpeditionEntry.GetByID(exec.arguments[2]);
                    if (expeditionDef == null)
                    {
                        Debug.LogError($"{exec.Type}: expedition [{exec.arguments[2]}] not found");
                        return false;
                    }

                    bool withFeatures = exec.Type != Event.EventEntry.ExecutionType.PartyMIA && exec.Type != Event.EventEntry.ExecutionType.CharaMIA;
                    bool replaceFeatures = exec.Type == Event.EventEntry.ExecutionType.CharaMIAWithReplacedFeatures
                        || exec.Type == Event.EventEntry.ExecutionType.PartyMIAWithReplacedFeatures;
                    if (withFeatures && expeditionDef.isUnique)
                    {
                        Debug.LogError($"{exec.Type}: custom features require a non-unique expedition [{exec.arguments[2]}]");
                        return false;
                    }
                    var featureKeywords = withFeatures ? exec.arguments.Skip(5).ToList() : null;
                    int? progressBudget = null;
                    if (withFeatures)
                    {
                        for (int i = featureKeywords.Count - 1; i >= 0; i--)
                        {
                            var argument = featureKeywords[i];
                            if (argument == null || (argument != "progressBudget" && !argument.StartsWith("progressBudget=", StringComparison.Ordinal))) continue;
                            if (progressBudget.HasValue || !argument.StartsWith("progressBudget=", StringComparison.Ordinal)
                                || !int.TryParse(argument.Substring("progressBudget=".Length), System.Globalization.NumberStyles.None,
                                    System.Globalization.CultureInfo.InvariantCulture, out int budget))
                            {
                                Debug.LogError($"{exec.Type}: expected at most one progressBudget=INTEGER (>=0)");
                                return false;
                            }
                            progressBudget = budget;
                            featureKeywords.RemoveAt(i);
                        }
                    }

                    if (!FactionUtility.TryGetMemberType(exec.arguments[4], out var status))
                    {
                        Debug.LogError($"{exec.Type}: MemberType [{exec.arguments[4]}] not found (event {owner.CurrentEventID})");
                        return false;
                    }
                    if (owner.Targets.TryGetValue(exec.arguments[0], out var victims))
                    {
                        if (victims.Count < 1) return false;
                        var victimsFaction = UtilityEX.GetActiveFactionFrom(victims);
                        if (!status.isPrisoner && status.isMember) return false;

                        Manageable_Party kidnapLoc = null;
                        if (victimsFaction is Manageable_Party && victimsFaction.FactionOwnerRoot == kidnapFaction)
                        {   // keep same party
                            kidnapLoc = victimsFaction as Manageable_Party;
                        }
                        else
                        {   // create new party
                            kidnapLoc = kidnapFaction.CreateParty();
                        }

                        if( Kidnap(victims, victimsFaction as Manageable_Party, new List<Character_Trainable>(), kidnapLoc, exec.arguments[2], status, exec.arguments[3], featureKeywords, replaceFeatures, progressBudget))
                        {
                            kidnapLoc.Job.AddResult(LocalizeDictionary.QueryThenParse(exec.arguments[3]), new List<string>(), victims, true);
                            ExpeditionUtility.StartBeginEvent(kidnapLoc.Job);
                            return true;
                        }
                        else return false;
                    }
                }
                return false;
            case Event.EventEntry.ExecutionType.PartyKidnap:
                if (exec.arguments.Count >= 5)
                {
                    if (debug)
                    {
                        Debug.Log($"PartyKidnap called on [{String.Join("|", exec.arguments)}]");
                    }

                    if (owner.Targets.TryGetValue(exec.arguments[0], out var victims) && owner.Targets.TryGetValue(exec.arguments[1], out var kidnappers) && FactionUtility.TryGetMemberType(exec.arguments[4], out var status))
                    {
                        Debug.Log($"PartyKidnap scoped, victims {victims.Count} kidnappers {kidnappers.Count}");
                        if (victims.Count < 1 || kidnappers.Count < 1) return false;
                        Manageable_Party kidnapLoc = UtilityEX.GetActiveFactionFrom(kidnappers) as Manageable_Party;
                        Debug.Log($"PartyKidnap scoped, kidnapLoc {((kidnapLoc == null || kidnapLoc.MainExit == null) ? "null" : "exist")} status {status}");
                        if (kidnapLoc == null || kidnapLoc.MainExit == null) return false;
                        if (!status.isPrisoner && status.isMember) return false;

                        var victimsFaction = UtilityEX.GetActiveFactionFrom(victims);

                        if (Kidnap(victims, victimsFaction as Manageable_Party, new List<Character_Trainable>(), kidnapLoc, exec.arguments[2], status, exec.arguments[3]))
                        {
                            kidnapLoc.Job.AddResult(LocalizeDictionary.QueryThenParse(exec.arguments[3]), new List<string>(), victims, true);
                            ExpeditionUtility.StartBeginEvent(kidnapLoc.Job);
                            return true;
                        }
                        else
                        {
                            Debug.Log($"PartyKidnap failed 2 on [{String.Join("|", exec.arguments)}]");
                            return false;
                        }
                    }
                    else
                    {
                        Debug.Log($"PartyKidnap failed on [{String.Join("|", exec.arguments)}]");
                    }
                }
                return false;
            case Event.EventEntry.ExecutionType.TerminateExpedition:
                if (exec.arguments.Count >= 1)
                {
                    List<Character_Trainable> targetActors = null;
                    if (owner.Targets.ContainsKey(exec.arguments[0]))
                    {
                        targetActors = owner.Targets[exec.arguments[0]];
                        var tf = UtilityEX.GetActiveFactionFrom(targetActors);
                        Manageable_Party targetFaction = tf == null ? null : tf as Manageable_Party;

                        if (targetFaction != null && targetFaction.Job != null && targetFaction.Job.Expedition != null)
                        {
                            targetFaction.Job.Expedition.CompleteProgress();
                        }
                        return true;
                    }
                }
                return false;
            case Event.EventEntry.ExecutionType.ResetExpedition:
                if (exec.arguments.Count >= 1)
                {
                    List<Character_Trainable> targetActors = null;
                    if (owner.Targets.ContainsKey(exec.arguments[0]))
                    {
                        targetActors = owner.Targets[exec.arguments[0]];
                        var tf = UtilityEX.GetActiveFactionFrom(targetActors);
                        Manageable_Party targetFaction = tf == null ? null : tf as Manageable_Party;

                        if (targetFaction != null && targetFaction.Job != null)
                        {
                            targetFaction.Job.Expedition.ResetProgress();
                            return true;
                        }
                    }
                }
                return false;
            case Event.EventEntry.ExecutionType.FactionExchangeInventory:
                if (exec.arguments.Count < 7) return false;

                if (bool.TryParse(exec.arguments[2], out var v1) && bool.TryParse(exec.arguments[3], out var v2) && bool.TryParse(exec.arguments[4], out var v3) && bool.TryParse(exec.arguments[5], out var v4))
                {
                    I_IsJobGiver faction_a = null, faction_b = null;

                    switch (exec.arguments[0])
                    {
                        case "self":
                            if (owner.Self != null)
                            {
                                faction_a = owner.Self.FactionManager.CurrentActiveParty != null ? owner.Self.FactionManager.CurrentActiveParty : owner.Self.FactionManager.CurrentlyActiveFaction;
                                if (faction_a == null) faction_a = owner.Self.FactionManager.Faction_Home;
                            }
                            break;
                        default:
                            if (owner.Targets.ContainsKey(exec.arguments[0])) faction_a = UtilityEX.GetActiveFactionFrom(owner.Targets[exec.arguments[0]]);
                            break;
                    }

                    if (owner.Targets.ContainsKey(exec.arguments[1])) faction_b = UtilityEX.GetActiveFactionFrom(owner.Targets[exec.arguments[1]]);
                    
                    if (faction_a == null || faction_b == null)
                    {
                        return false;
                    }

                    scr_System_CampaignManager.current.StartFactionExchange(faction_a, faction_b, v1, v2, v3, v4, exec.arguments[6]);
                    return true;
                }
                else return false;
            case Event.EventEntry.ExecutionType.JoinActiveFaction:
            case Event.EventEntry.ExecutionType.LeaveActiveFaction:
            {
                if (exec.arguments.Count < 4) return false;
                var joinOptions = new List<Event.EventEntry.Options>();
                owner.StoredOptions[exec.arguments[0]] = joinOptions;
                if (!TryResolveExecTargets(owner, exec.arguments[1], out var joinCandidates) || !TryResolveExecTargets(owner, exec.arguments[2], out var joinFactionRefs))
                {
                    Debug.LogError($"JoinActiveFaction missing target scopeKey {exec.arguments[1]} or {exec.arguments[2]}");
                    return true;
                }
                var joinFactionRef = joinFactionRefs.Find(x => x != null);
                I_IsJobGiver joinActive = joinFactionRef == null ? null
                    : joinFactionRef.FactionManager.CurrentActiveParty != null ? (I_IsJobGiver)joinFactionRef.FactionManager.CurrentActiveParty : joinFactionRef.FactionManager.CurrentlyActiveFaction;
                var joinFaction = joinActive?.FactionOwnerRoot;
                if (joinFaction == null || !FactionUtility.TryGetMemberType(exec.arguments[3], out var joinType)) return true;

                string joinErrorKey;
                if (exec.Type == Event.EventEntry.ExecutionType.LeaveActiveFaction) joinOptions.AddRange(joinFaction.BuildLeaveOptions(joinType, joinCandidates, out joinErrorKey));
                else joinOptions.AddRange(joinFaction.BuildJoinOptions(joinType, joinCandidates, out joinErrorKey));
                // handler texts may name the post (e.g. work_post_joinOption) - the type asked for, as FactionJoinUtility does
                foreach (var op in joinOptions) if (op != null && op.option != null) op.option = op.option.Replace("$memberType$", joinType.DisplayName);
                if (joinOptions.Count == 0 && exec.arguments.Count >= 5 && exec.arguments[4] != "" && !string.IsNullOrEmpty(joinErrorKey))
                    owner.AppendStrings[exec.arguments[4]] = new List<string>() { LocalizeDictionary.QueryThenParse(joinErrorKey) };
                return true;
            }
            case Event.EventEntry.ExecutionType.JoinReachableFactionsByTag:
            {
                if (exec.arguments.Count < 3) return false;
                var tagOptions = new List<Event.EventEntry.Options>();
                owner.StoredOptions[exec.arguments[0]] = tagOptions;
                if (!TryResolveExecTargets(owner, exec.arguments[1], out var tagCandidates))
                {
                    Debug.LogError($"JoinReachableFactionsByTag missing target scopeKey {exec.arguments[1]}");
                    return true;
                }
                var tagCandidate = tagCandidates.Find(x => x != null);
                if (tagCandidate == null) return true;
                tagOptions.AddRange(FactionJoinUtility.BuildReachableJoinOptionsByTag(tagCandidate, exec.arguments[2], true));
                FactionJoinUtility.MarkRandomDefaultAccept(tagOptions);
                return true;
            }
            case Event.EventEntry.ExecutionType.LeaveHeldFactionsByTag:
            {
                if (exec.arguments.Count < 3) return false;
                var heldOptions = new List<Event.EventEntry.Options>();
                owner.StoredOptions[exec.arguments[0]] = heldOptions;
                if (!TryResolveExecTargets(owner, exec.arguments[1], out var heldCandidates))
                {
                    Debug.LogError($"LeaveHeldFactionsByTag missing target scopeKey {exec.arguments[1]}");
                    return true;
                }
                var heldCandidate = heldCandidates.Find(x => x != null);
                if (heldCandidate == null) return true;
                heldOptions.AddRange(FactionJoinUtility.BuildHeldLeaveOptionsByTag(heldCandidate, exec.arguments[2], out var heldText));
                if (exec.arguments.Count >= 4 && exec.arguments[3] != "") owner.AppendStrings[exec.arguments[3]] = new List<string>() { heldText };
                return true;
            }
            case Event.EventEntry.ExecutionType.ExistStoredOptions:
                return exec.arguments.Count >= 1 && owner.StoredOptions.TryGetValue(exec.arguments[0], out var existingOptions) && existingOptions.Count > 0;
            case Event.EventEntry.ExecutionType.StartCardShopCallback:
            {
                var campaign = scr_System_CampaignManager.current;
                if (exec.arguments.Count != 2 ||
                    !TryResolveExecTargets(owner, exec.arguments[0], out var buyers) || buyers.Count != 1 ||
                    buyers[0] != campaign.Player ||
                    !TryResolveExecTargets(owner, exec.arguments[1], out var clerks) || clerks.Count != 1 ||
                    !campaign.CanBrowseCardPacks(clerks[0])) return false;
                var clerk = clerks[0];
                scr_UpdateHandler.current.AddEventCallback(() => campaign.OpenCardShop(clerk));
                return true;
            }
            case Event.EventEntry.ExecutionType.StartRetailTrade:
            case Event.EventEntry.ExecutionType.StartRetailTradeCallback:
            {
                if (exec.arguments.Count < 2) return false;

                if (!TryResolveExecTargets(owner, exec.arguments[0], out var traders) || traders.Count < 1 || traders[0] == null) return false;
                var trader = traders[0];

                Manageable shop = null;
                if (exec.arguments[1] == "jobOwner")
                {
                    I_IsJobGiver jobOwner = null;
                    if (owner.AppendStrings.TryGetValue(CraneMachineUtility.SourceJobRefKey, out var refs) && refs != null && refs.Count > 0 && int.TryParse(refs[0], out int jobRef))
                    {
                        var job = scr_System_CampaignManager.current.FindJobInstanceByID(jobRef, false);
                        if (job != null) jobOwner = job.FactionOwner;
                    }
                    if (jobOwner == null && trader.CurrentJob != null) jobOwner = trader.CurrentJob.FactionOwner;
                    shop = jobOwner as Manageable ?? jobOwner?.Faction;
                }
                else
                {
                    if (!TryResolveExecTargets(owner, exec.arguments[1], out var sellers) || sellers.Count < 1 || sellers[0] == null) return false;
                    shop = sellers[0].FactionManager.CurrentlyActiveFaction;
                }
                if (shop == null) return false;

                var payer = trader.FactionManager.HomeFactions.Count > 0 ? trader.FactionManager.HomeFactions[0] : null;
                // resolved now so the parties match the event's state; only opening the menu is deferred, queued behind the
                // AddLog_Line callbacks already enqueued by this and earlier entries so the menu opens after the line displays
                if (exec.Type == Event.EventEntry.ExecutionType.StartRetailTradeCallback)
                    scr_UpdateHandler.current.AddEventCallback(() => scr_System_CampaignManager.current.StartRetailExchange(trader, payer, shop));
                else
                    scr_System_CampaignManager.current.StartRetailExchange(trader, payer, shop);
                return true;
            }
            case Event.EventEntry.ExecutionType.StartDuel:
            {
                if (exec.arguments.Count < 2 || !MistEra.Duels.DuelCatalog.Available) return false;
                if (!TryResolveExecTargets(owner, exec.arguments[0], out var duelist1) || duelist1.Count < 1 || duelist1[0] == null) return false;
                if (!TryResolveExecTargets(owner, exec.arguments[1], out var duelist2) || duelist2.Count < 1 || duelist2[0] == null) return false;
                if (duelist1[0] != scr_System_CampaignManager.current.Player)
                {
                    Debug.LogError($"StartDuel: duelist 1 [{duelist1[0].CallName}] is not the player");
                    return false;
                }
                return scr_panel_Cellphone.RequestDuel(duelist1[0], duelist2[0]);
            }
            case Event.EventEntry.ExecutionType.StartEvent:
                if (exec.arguments.Count >= 4)
                {
                    // an unknown event ID never started anything (the instance cleared itself) - still a success, as before
                    var startEvDef = scr_System_Serializer.current.GetEventByID(exec.arguments[1]);
                    if (startEvDef == null) return true;
                    var startEvLabel = exec.arguments[2];
                    var startEvInjectKey = exec.arguments[3] != "" && owner.Self != null ? exec.arguments[3] : "";
                    owner.AppendStrings.TryGetValue(ExpeditionUtility.FeatureKeywordsKey, out var startEvFeatures);
                    var startEvHandler = scr_UpdateHandler.current.EventHandler;
                    switch (exec.arguments[0])
                    {
                        case "self":
                            if (owner.Self != null) StartEventResult(owner, startEvHandler, owner.Self, startEvDef, startEvLabel, startEvInjectKey, startEvFeatures);
                            break;
                        case "":
                            StartEventResult(owner, startEvHandler, null, startEvDef, startEvLabel, startEvInjectKey, startEvFeatures);
                            break;
                        default:
                            // indexed walk of the owner's own list, no copy: a started event never edits the owner's targets
                            if (owner.Targets.TryGetValue(exec.arguments[0], out var startEvTargets))
                                for (int i = 0; i < startEvTargets.Count; i++)
                                    StartEventResult(owner, startEvHandler, startEvTargets[i], startEvDef, startEvLabel, startEvInjectKey, startEvFeatures);
                            break;
                    }

                    return true;
                }
                else return false;
            case Event.EventEntry.ExecutionType.CopyTargets:
            {
                if (exec.arguments.Count < 2 || string.IsNullOrEmpty(exec.arguments[1])) return false;
                if (!TryResolveExecTargets(owner, exec.arguments[0], out var copySource) || copySource == null) return false;
                var copied = copySource.FindAll(x => x != null);
                if (copied.Count < 1) return false;

                bool copyAdd = exec.arguments.Count >= 3 && exec.arguments[2] == "add";
                if (copyAdd && owner.Targets.TryGetValue(exec.arguments[1], out var copyDest) && copyDest != null)
                {
                    foreach (var c in copied) if (!copyDest.Contains(c)) copyDest.Add(c);
                }
                else owner.Targets[exec.arguments[1]] = new List<Character_Trainable>(copied);
                return true;
            }
            case Event.EventEntry.ExecutionType.TeleportToFaction:
            {
                if (exec.arguments.Count < 1) return false;
                if (!TryResolveExecTargets(owner, exec.arguments[0], out var tpChars) || tpChars == null) return false;
                var tpFactionID = exec.arguments.Count >= 2 ? exec.arguments[1] : "";
                Manageable tpFixed = null;
                if (!string.IsNullOrEmpty(tpFactionID))
                {
                    tpFixed = scr_System_CampaignManager.current.FindFactionByID(tpFactionID);
                    if (tpFixed == null)
                    {
                        Debug.LogError($"TeleportToFaction: faction [{tpFactionID}] not found");
                        return false;
                    }
                }

                bool tpAny = false;
                foreach (var c in tpChars)
                {
                    if (c == null) continue;
                    var tpDest = tpFixed ?? (c.FactionManager.HomeFactions.Count > 0 ? c.FactionManager.HomeFactions[0] : null);
                    if (tpDest == null || tpDest.MainExit == null)
                    {
                        Debug.LogError($"TeleportToFaction: no destination for [{c.CallName}] (faction [{(tpDest == null ? "none" : tpDest.ID)}] has no main exit)");
                        continue;
                    }
                    c.ChangeCurrentJob(null);
                    scr_System_CampaignManager.current.MoveCharacterTo(c, tpDest.MainExit);
                    tpAny = true;
                }
                return tpAny;
            }
            case Event.EventEntry.ExecutionType.ReleaseFromMIA:
            {
                if (exec.arguments.Count < 1) return false;
                if (!TryResolveExecTargets(owner, exec.arguments[0], out var releaseChars) || releaseChars == null) return false;

                bool releasedAny = false;
                foreach (var c in new List<Character_Trainable>(releaseChars))
                {
                    if (c == null) continue;
                    var miaParty = c.FactionManager.CurrentLockedParty;
                    if (miaParty == null) continue;

                    // last real captive leaving: complete the expedition so removeOnComplete can drop the instance
                    bool lastCaptive = true;
                    foreach (var other in miaParty.ManagedChara)
                    {
                        if (other == null || other == c || other.isTemporaryActor || miaParty.GetMemberType(other).isHidden) continue;
                        lastCaptive = false;
                        break;
                    }
                    var miaJob = miaParty.Job;
                    var miaExp = miaJob?.Expedition;
                    var miaExpBase = miaExp?.Base;
                    if (lastCaptive) miaExp?.CompleteProgress();

                    c.ChangeCurrentJob(null);
                    // unlock + RemoveFromFaction (party outfit dropped; an emptied non-player party deletes itself)
                    c.FactionManager.RemoveFromParty(miaParty, false, true);
                    foreach (var f in c.FactionManager.Factions) f.FactionOwnerRoot.NotifyCharaRescued(c);
                    releasedAny = true;

                    if (lastCaptive && miaExpBase != null && !miaExpBase.isUnique && miaExpBase.removeOnComplete
                        && miaJob.ActorCount == 0)
                    {
                        // The party may have deleted its job already; use the captured job, never recreate it via party.Job.
                        miaJob.ExpeditionActive = false;
                        miaJob.status = Job_Expedition.ExpeditionStatus.inactive;
                        miaJob.SetExpedition(null);
                        scr_System_CampaignManager.current.TryCleanupExpedition(miaExp);
                    }

                    // homecoming (Expedition.returnEventID): self = her, supervisor = the player; queued, so it plays after
                    // this event. Her kidnap snapshot is dropped on her next hourly update, after the homecoming read it.
                    c.NotifyMIASnapshotReleased();
                    if (miaExpBase != null && !string.IsNullOrEmpty(miaExpBase.returnEventID))
                    {
                        var homecoming = new EventInstance(c, miaExpBase.returnEventID, miaExpBase.returnEventLabel ?? "", immediateInit: false);
                        ExpeditionUtility.InjectFeatureKeywords(homecoming.AppendStrings, miaExp);
                        // it tells the player she is back: shown even though the player can't see her (an NPC-self event
                        // is otherwise only displayed while she is visible to the player - she was just teleported home)
                        homecoming.displayOverride = true;
                        var player = scr_System_CampaignManager.current.Player;
                        if (player != null) homecoming.Targets["supervisor"] = new List<Character_Trainable>() { player };
                        homecoming.LoadNext(miaExpBase.returnEventID, miaExpBase.returnEventLabel ?? "");
                        scr_UpdateHandler.current.EventHandler.StartEvent(homecoming, false);
                    }
                }
                return releasedAny;
            }
            case Event.EventEntry.ExecutionType.RollWeighted:
            {
                if (exec.arguments.Count < 3 || string.IsNullOrEmpty(exec.arguments[0])) return false;
                var rollIDs = new List<string>();
                var rollWeights = new List<float>();
                float rollTotal = 0f;
                for (int i = 1; i + 1 < exec.arguments.Count; i += 2)
                {
                    if (string.IsNullOrEmpty(exec.arguments[i])) continue;
                    if (!float.TryParse(exec.arguments[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var w) || w <= 0f) continue;
                    rollIDs.Add(exec.arguments[i]);
                    rollWeights.Add(w);
                    rollTotal += w;
                }
                if (rollIDs.Count < 1) return false;

                float roll = UnityEngine.Random.Range(0f, rollTotal);
                string picked = rollIDs[rollIDs.Count - 1];
                for (int i = 0; i < rollIDs.Count; i++)
                {
                    if (roll < rollWeights[i]) { picked = rollIDs[i]; break; }
                    roll -= rollWeights[i];
                }
                owner.AppendStrings[exec.arguments[0]] = new List<string>() { picked };
                return true;
            }
            case Event.EventEntry.ExecutionType.AppendStringEquals:
                if (exec.arguments.Count < 2) return false;
                return owner.AppendStrings.TryGetValue(exec.arguments[0], out var appendValues) && appendValues != null && appendValues.Contains(exec.arguments[1]);
            case Event.EventEntry.ExecutionType.AppendStringContains:
                if (exec.arguments.Count < 2) return false;
                return owner.AppendStrings.TryGetValue(exec.arguments[0], out var containValues) && containValues != null && containValues.Contains(exec.arguments[1]);
            case Event.EventEntry.ExecutionType.RequestFallbackWorker:
            case Event.EventEntry.ExecutionType.RequestFallbackWorkerFromLocalWorld:
            {
                if (exec.arguments.Count < 4 || string.IsNullOrEmpty(exec.arguments[0])) return false;
                int requestCount = 1;
                if (exec.arguments.Count >= 5 && !int.TryParse(exec.arguments[4], out requestCount)) return false;
                bool allowReuse = true;
                if (exec.arguments.Count >= 6 && !bool.TryParse(exec.arguments[5], out allowReuse)) return false;

                var campaign = scr_System_CampaignManager.current;
                Manageable requestFrom;
                if (exec.Type == Event.EventEntry.ExecutionType.RequestFallbackWorkerFromLocalWorld)
                {
                    if (!TryResolveExecTargets(owner, exec.arguments[1], out var localActors) || localActors == null) return false;
                    var candidates = localActors.Where(c => c != null).ToList();
                    if (candidates.Count < 1) return false;
                    var anchor = Utility.GetRandomElement(candidates);
                    var location = campaign.Map.FindRoomByChara(anchor.RefID);
                    var faction = location?.FactionOwner?.FactionOwnerRoot;
                    var worldID = faction is Manageable_World ? faction.ID : Manageable.ResolveWorldID(faction);
                    if (string.IsNullOrEmpty(worldID))
                    {
                        Debug.LogError($"RequestFallbackWorkerFromLocalWorld: no world resolved at [{anchor.RefID}]'s location");
                        return false;
                    }
                    requestFrom = campaign.FindOrAddWorldFaction(worldID);
                }
                else requestFrom = campaign.FindFactionByID(exec.arguments[1]);
                if (requestFrom == null)
                {
                    Debug.LogError($"{exec.Type}: provider [{exec.arguments[1]}] not found");
                    return false;
                }

                // never hand out the same worker twice within one event (e.g. lead + support from the same role)
                var held = new HashSet<Character_Trainable>();
                foreach (var heldList in owner.Targets.Values) if (heldList != null) held.UnionWith(heldList);

                var lent = FallbackWorkerManager.RequestOnDemand(requestFrom, exec.arguments[2], exec.arguments[3], requestCount, allowReuse, held);
                owner.LentWorkers.AddRange(lent);
                if (lent.Count > 0)
                {
                    if (!owner.Targets.TryGetValue(exec.arguments[0], out var lentInto) || lentInto == null)
                        owner.Targets[exec.arguments[0]] = lentInto = new List<Character_Trainable>();
                    foreach (var c in lent) if (!lentInto.Contains(c)) lentInto.Add(c);
                }
                return lent.Count >= requestCount;
            }
            case Event.EventEntry.ExecutionType.ReleaseFallbackWorker:
            {
                if (exec.arguments.Count < 1) return false;
                if (!TryResolveExecTargets(owner, exec.arguments[0], out var releaseWorkers) || releaseWorkers == null) return false;
                bool releasedWorker = false;
                foreach (var c in releaseWorkers) releasedWorker = FallbackWorkerManager.ReleaseToPool(c) || releasedWorker;
                return releasedWorker;
            }
            case Event.EventEntry.ExecutionType.MoveToTargetRoom:
            {
                if (exec.arguments.Count < 2) return false;
                if (!TryResolveExecTargets(owner, exec.arguments[0], out var movers) || movers == null) return false;
                if (!TryResolveExecTargets(owner, exec.arguments[1], out var anchors) || anchors == null) return false;
                var anchor = anchors.Find(x => x != null);
                if (anchor == null) return false;
                var anchorRoom = scr_System_CampaignManager.current.Map.FindRoomByChara(anchor.RefID);
                if (anchorRoom == null) return false;

                bool movedAny = false;
                foreach (var c in movers)
                {
                    if (c == null || c == anchor) continue;
                    if (c.IsDormant) c.SetDormant(false);
                    c.ChangeCurrentJob(null);
                    scr_System_CampaignManager.current.MoveCharacterTo(c, anchorRoom);
                    movedAny = true;
                }
                return movedAny;
            }
            case Event.EventEntry.ExecutionType.SleepSexAction:
                return SleepSexUtility.Execute(owner, exec.arguments);
            case Event.EventEntry.ExecutionType.DisruptSleep:
            {
                if (exec.arguments.Count < 1) return false;
                bool discardWakeOutput = false;
                if (exec.arguments.Count > 1 && !bool.TryParse(exec.arguments[1], out discardWakeOutput)) return false;
                if (!TryResolveExecTargets(owner, exec.arguments[0], out var sleepers) || sleepers == null) return false;
                bool allAwake = true;
                foreach (var c in sleepers)
                {
                    if (c == null) continue;
                    DisruptSleepForEvent(c, owner, discardWakeOutput);
                    allAwake = allAwake && !c.isSleeping;
                }
                return allAwake;
            }
            case Event.EventEntry.ExecutionType.Redress:
            {
                if (exec.arguments.Count < 1) return false;
                if (!TryResolveExecTargets(owner, exec.arguments[0], out var dressers) || dressers == null) return false;
                var redressLayer = BodyEquipLayer.None;
                if (exec.arguments.Count >= 2 && exec.arguments[1] != "" && !Enum.TryParse(exec.arguments[1], out redressLayer))
                {
                    Debug.LogError($"Redress: unknown layer [{exec.arguments[1]}]");
                    return false;
                }
                bool dressedAny = false;
                foreach (var c in dressers)
                {
                    if (c == null) continue;
                    c.Redress(redressLayer);
                    dressedAny = true;
                }
                return dressedAny;
            }
            case Event.EventEntry.ExecutionType.StoreMIAExperienceGain:
            {
                if (exec.arguments.Count < 3 || exec.arguments[2] == "") return false;
                if (!TryResolveExecTargets(owner, exec.arguments[0], out var gainChars) || gainChars == null) return false;
                var gainChara = gainChars.Find(x => x != null);
                if (gainChara == null || !TryGetMIAExperienceGain(gainChara, exec.arguments[1], out int gained)) return false;
                owner.AppendStrings[exec.arguments[2]] = new List<string>() { gained.ToString() };
                return true;
            }
            case Event.EventEntry.ExecutionType.AddToPartyHidden:
                return EventExecutors_Expedition.AddToPartyHidden(owner, exec.arguments);
            case Event.EventEntry.ExecutionType.PrisonResolve:
                return PrisonCommand.Resolve(owner, exec.arguments);
            case Event.EventEntry.ExecutionType.ModReputation:
                return ReputationUtility.ExecuteMod(owner, exec.arguments);
            case Event.EventEntry.ExecutionType.ModExpeditionProgress:
                return EventExecutors_Expedition.ModExpeditionProgress(owner, exec.arguments);
            case Event.EventEntry.ExecutionType.IngestItem:
                return EventExecutors_Expedition.IngestItem(owner, exec.arguments);
            case Event.EventEntry.ExecutionType.ApplyPartyOutfit:
                return EventExecutors_Expedition.ApplyPartyOutfit(owner, exec);
            case Event.EventEntry.ExecutionType.RevertPartyOutfit:
                return EventExecutors_Expedition.RevertPartyOutfit(owner, exec.arguments);
            case Event.EventEntry.ExecutionType.ListWardrobeOutfits:
                return EventExecutors_Wardrobe.ListWardrobeOutfits(owner, exec.arguments);
            case Event.EventEntry.ExecutionType.ApplySelectedOutfit:
                return EventExecutors_Wardrobe.ApplySelectedOutfit(owner, exec.arguments);
            case Event.EventEntry.ExecutionType.HourIn:
                return EventExecutors_Expedition.HourIn(exec.arguments);
            case Event.EventEntry.ExecutionType.ClassifyDay:
                return EventExecutors_Expedition.ClassifyDay(owner, exec.arguments);
            case Event.EventEntry.ExecutionType.AssignResidence:
                return ResidenceUtility.AssignResidence(owner, exec.arguments);
            case Event.EventEntry.ExecutionType.BindExpPlugs:
                return ExpInitPipeline.ExecuteBindExpPlugs(owner, exec.arguments);
            case Event.EventEntry.ExecutionType.GenerateFaction:
                return FactionGeneratorUtility.ExecuteGenerateFaction(owner, exec.arguments);
            case Event.EventEntry.ExecutionType.GenerateHouseholdFor:
                return FactionGeneratorUtility.ExecuteGenerateHouseholdFor(owner, exec.arguments);
            case Event.EventEntry.ExecutionType.AssignResidenceExisting:
                return ResidenceUtility.AssignResidenceExisting(owner, exec.arguments);
            case Event.EventEntry.ExecutionType.GrantVisitAccess:
                return ResidenceUtility.GrantVisitAccess(owner, exec.arguments);
            case Event.EventEntry.ExecutionType.AssignHotelGuest:
                return ResidenceUtility.AssignHotelGuest(owner, exec.arguments);
            case Event.EventEntry.ExecutionType.CheckOutHotelGuest:
                return ResidenceUtility.CheckOutHotelGuest(owner, exec.arguments);
            case Event.EventEntry.ExecutionType.FactionHasItem:
            {
                if (exec.arguments.Count < 3 || !int.TryParse(exec.arguments[2], out int need) || need < 1) return false;
                var f = ResolveApprovalFactionArg(owner, exec.arguments[0]);
                return f != null && f.Inventory != null && f.Inventory.GetItemCount(exec.arguments[1]) >= need;
            }
            case Event.EventEntry.ExecutionType.AddApprovalOption:
            {
                if (exec.arguments.Count < 1) return false;
                string optKey = GetFirstAppendString(owner, "approvalOptionsKey");
                if (string.IsNullOrEmpty(optKey)) optKey = "feeOptions";
                bool isDefault = exec.arguments.Count >= 2 && exec.arguments[1].Equals("true", System.StringComparison.OrdinalIgnoreCase);
                if (!owner.StoredOptions.TryGetValue(optKey, out var list))
                {
                    list = new List<Event.EventEntry.Options>();
                    owner.StoredOptions[optKey] = list;
                }
                list.Add(new Event.EventEntry.Options()
                {
                    option = LocalizeDictionary.QueryThenParse(exec.arguments[0]),
                    isDefaultAccept = isDefault,
                    onSelect = ev => InvokeEventCallback(ev, "approve")
                });
                return true;
            }
            case Event.EventEntry.ExecutionType.AddExchangeOption:
            {
                if (exec.arguments.Count < 6 || string.IsNullOrEmpty(exec.arguments[0])) return false;
                string optKey = exec.arguments[0];
                string labelKey = exec.arguments[1];
                string payItemID = exec.arguments[2];
                if (!int.TryParse(exec.arguments[3], out int payCount) || payCount < 1) return false;
                string grantItemID = exec.arguments[4];
                if (!int.TryParse(exec.arguments[5], out int grantCount) || grantCount < 1) return false;
                bool isDefault = exec.arguments.Count >= 7 && exec.arguments[6].Equals("true", System.StringComparison.OrdinalIgnoreCase);

                var payer = ResolveApprovalFactionArg(owner, "$payerFactionID");
                var venue = ResolveApprovalFactionArg(owner, "$venueFactionID");
                // only a player faction pays (RecreationUtility.ChargeEntranceFee's rule): NPC households keep no money
                // reserve, so theirs is granted without the payment
                bool charges = payer != null && payer.isPlayerFaction;
                bool canAfford = payer != null && payer.Inventory != null && (!charges || payer.Inventory.GetItemCount(payItemID) >= payCount);

                string ItemText(string itemID, int count)
                {
                    var itemBase = scr_System_Serializer.current?.index_Item_Base?.GetByID(itemID);
                    string text = itemBase == null ? itemID : itemBase.DisplayName;
                    return count > 1 ? $"{text} x{count}" : text;
                }

                string disabledTip = "";
                if (!canAfford)
                {
                    disabledTip = LocalizeDictionary.QueryThenParse("ui_RequireFactionExisting_inventoryItemBaseID")
                        .Replace("$faction$", payer == null ? "-" : payer.FactionDisplayName)
                        .Replace("$name$", ItemText(payItemID, payCount));
                }

                if (!owner.StoredOptions.TryGetValue(optKey, out var list))
                {
                    list = new List<Event.EventEntry.Options>();
                    owner.StoredOptions[optKey] = list;
                }
                list.Add(new Event.EventEntry.Options()
                {
                    option = LocalizeDictionary.QueryThenParse(labelKey),
                    isDefaultAccept = isDefault && canAfford,
                    disabledReasonText = disabledTip,
                    onSelect = !canAfford ? null : (System.Action<EventInstance>)(ev =>
                    {
                        if (payer != null && payer.Inventory != null)
                        {
                            int taken = charges ? payer.Inventory.ConsumeStock(payItemID, payCount) : 0;
                            if (taken > 0 && venue != null && venue != payer && venue.Inventory != null)
                                venue.Inventory.AddItem(WorldManager.Instantiate(payItemID, "", taken));
                            if (taken > 0 || !charges)
                            {
                                payer.Inventory.AddItem(WorldManager.Instantiate(grantItemID, "", grantCount));
                                ev.AppendStrings["exchangeResultText"] = new List<string>() { LocalizeDictionary.QueryThenParse(charges ? "ui_event_exchange_done" : "ui_event_exchange_granted")
                                    .Replace("$faction$", payer.FactionDisplayName)
                                    .Replace("$pay$", ItemText(payItemID, taken))
                                    .Replace("$grant$", ItemText(grantItemID, grantCount))
                                    .Replace("$have$", payer.Inventory.GetItemCount(grantItemID).ToString()) };
                            }
                        }
                    })
                });
                return true;
            }
            case Event.EventEntry.ExecutionType.JumpToAppendEvent:
            {
                if (exec.arguments.Count < 1) return false;
                string targetEv = GetFirstAppendString(owner, exec.arguments[0]);
                if (string.IsNullOrEmpty(targetEv)) return false;
                string targetLabel = exec.arguments.Count >= 2 ? exec.arguments[1] : "";
                if (!string.IsNullOrEmpty(targetLabel) && targetLabel.Length > 2 && targetLabel[0] == '$' && targetLabel[targetLabel.Length - 1] == '$')
                {
                    targetLabel = GetFirstAppendString(owner, targetLabel.Substring(1, targetLabel.Length - 2)) ?? "";
                }
                owner.LoadNext(targetEv, targetLabel);
                return true;
            }
            case Event.EventEntry.ExecutionType.FilterTargets:
            {
                if (exec.arguments.Count < 3 || string.IsNullOrEmpty(exec.arguments[1])) return false;
                string destKey = exec.arguments[1];
                string mode = exec.arguments[2];
                var matched = new List<Character_Trainable>();
                if (TryResolveExecTargets(owner, exec.arguments[0], out var sourceList) && sourceList != null)
                {
                    if (mode == "canAct")
                    {
                        foreach (var c in sourceList) if (c != null && c.canAct && !matched.Contains(c)) matched.Add(c);
                    }
                    else if (mode == "passive")
                    {
                        foreach (var c in sourceList) if (c != null && !c.canAct && !matched.Contains(c)) matched.Add(c);
                    }
                    else if (mode == "hasHand")
                    {
                        foreach (var c in sourceList) if (c != null && c.Body != null && c.Body.HasHand && !matched.Contains(c)) matched.Add(c);
                    }
                    else if (mode == "noHand")
                    {
                        foreach (var c in sourceList) if (c != null && (c.Body == null || !c.Body.HasHand) && !matched.Contains(c)) matched.Add(c);
                    }
                    else if (mode == "canActWithHand")
                    {
                        foreach (var c in sourceList) if (c != null && c.canAct && c.Body != null && c.Body.HasHand && !matched.Contains(c)) matched.Add(c);
                    }
                    else if (mode == "passiveWithHand")
                    {
                        foreach (var c in sourceList) if (c != null && !c.canAct && c.Body != null && c.Body.HasHand && !matched.Contains(c)) matched.Add(c);
                    }
                    else if (mode == "wouldDeflate")
                    {
                        foreach (var c in sourceList) if (c != null && HasShowerExpellableContents(c) && !matched.Contains(c)) matched.Add(c);
                    }
                    else if (mode == "player" || mode == "nonPlayer")
                    {
                        var player = scr_System_CampaignManager.current.Player;
                        bool wantPlayer = mode == "player";
                        foreach (var c in sourceList) if (c != null && (c == player) == wantPlayer && !matched.Contains(c)) matched.Add(c);
                    }
                    else if ((mode == "hasPermission" || mode == "hasVoluntaryPermission") && exec.arguments.Count >= 5)
                    {
                        string permID = exec.arguments[3];
                        bool voluntaryOnly = mode == "hasVoluntaryPermission";
                        if (TryResolveExecTargets(owner, exec.arguments[4], out var holders) && holders != null && holders.Count > 0)
                        {
                            var holder = holders.Find(h => h != null);
                            if (holder != null)
                            {
                                foreach (var c in sourceList)
                                {
                                    if (c == null || c == holder) continue;
                                    var query = PermissionService.Query(c, holder, permID);
                                    bool ok = voluntaryOnly ? query.HasVoluntaryPermission : query.HasPermission;
                                    if (ok && voluntaryOnly && c.Relationships != null)
                                    {
                                        if (c.Relationships.HasIntimidatedPressure(holder)) ok = false;
                                        else
                                        {
                                            string attID = c.Relationships.GetCurrentAttitude()?.ID;
                                            if (attID == "character_attitude_afraid" || attID == "character_attitude_terrified") ok = false;
                                        }
                                    }
                                    if (ok && !matched.Contains(c))
                                        matched.Add(c);
                                }
                            }
                        }
                    }
                    else if (mode == "exclude" && exec.arguments.Count >= 4)
                    {
                        TryResolveExecTargets(owner, exec.arguments[3], out var excluded);
                        foreach (var c in sourceList)
                        {
                            if (c == null) continue;
                            if (excluded != null && excluded.Contains(c)) continue;
                            if (!matched.Contains(c)) matched.Add(c);
                        }
                    }
                }
                owner.Targets[destKey] = matched;
                owner.RelevantActors = null;
                return matched.Count > 0;
            }
            case Event.EventEntry.ExecutionType.PopFirstTarget:
            {
                if (exec.arguments.Count < 2 || string.IsNullOrEmpty(exec.arguments[0]) || string.IsNullOrEmpty(exec.arguments[1]))
                    return false;
                string queueKey = exec.arguments[0];
                string destKey = exec.arguments[1];
                if (!owner.Targets.TryGetValue(queueKey, out var queue) || queue == null)
                {
                    owner.Targets[destKey] = new List<Character_Trainable>();
                    return false;
                }
                while (queue.Count > 0 && queue[0] == null) queue.RemoveAt(0);
                if (queue.Count == 0)
                {
                    owner.Targets[destKey] = new List<Character_Trainable>();
                    return false;
                }
                var first = queue[0];
                queue.RemoveAt(0);
                owner.Targets[destKey] = new List<Character_Trainable>() { first };
                return true;
            }
            case Event.EventEntry.ExecutionType.PopRandomTarget:
            {
                if (exec.arguments.Count < 2 || string.IsNullOrEmpty(exec.arguments[0]) || string.IsNullOrEmpty(exec.arguments[1]))
                    return false;
                string destKey = exec.arguments[1];
                if (!owner.Targets.TryGetValue(exec.arguments[0], out var queue) || queue == null)
                {
                    owner.Targets[destKey] = new List<Character_Trainable>();
                    return false;
                }
                for (int i = queue.Count - 1; i >= 0; i--) if (queue[i] == null) queue.RemoveAt(i);
                if (queue.Count == 0)
                {
                    owner.Targets[destKey] = new List<Character_Trainable>();
                    return false;
                }
                int index = UnityEngine.Random.Range(0, queue.Count);
                var picked = queue[index];
                queue.RemoveAt(index);
                owner.Targets[destKey] = new List<Character_Trainable>() { picked };
                return true;
            }
            case Event.EventEntry.ExecutionType.RollCommandDC:
                return RollCommandDC(owner, exec);
            case Event.EventEntry.ExecutionType.CraneSetup:
                return CraneMachineUtility.Setup(owner, exec);
            case Event.EventEntry.ExecutionType.CraneCellHasPrize:
                return CraneMachineUtility.CellHasPrize(owner, exec);
            case Event.EventEntry.ExecutionType.CraneGrab:
                return CraneMachineUtility.Grab(owner, exec);
            case Event.EventEntry.ExecutionType.SetAppendString:
            {
                if (exec.arguments.Count < 2 || string.IsNullOrEmpty(exec.arguments[0])) return false;
                owner.AppendStrings[exec.arguments[0]] = new List<string>() { exec.arguments[1] ?? "" };
                return true;
            }
            case Event.EventEntry.ExecutionType.RemoveAppendStrings:
                for (int i = 0; i < exec.arguments.Count; i++)
                    if (!string.IsNullOrEmpty(exec.arguments[i])) owner.AppendStrings.Remove(exec.arguments[i]);
                return true;
            case Event.EventEntry.ExecutionType.ModAppendNumber:
            {
                if (exec.arguments.Count < 2 || string.IsNullOrEmpty(exec.arguments[0])
                    || !double.TryParse(exec.arguments[1], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var delta)
                    || double.IsNaN(delta) || double.IsInfinity(delta)) return false;
                double current = 0;
                if (owner.AppendStrings.TryGetValue(exec.arguments[0], out var curList)
                    && curList != null && curList.Count == 1
                    && double.TryParse(curList[0], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var parsed)
                    && !double.IsNaN(parsed) && !double.IsInfinity(parsed))
                {
                    current = parsed;
                }
                owner.AppendStrings[exec.arguments[0]] = new List<string>()
                {
                    (current + delta).ToString(System.Globalization.CultureInfo.InvariantCulture)
                };
                return true;
            }
            case Event.EventEntry.ExecutionType.RemoveFromPlayerParty:
            {
                var party = scr_System_CampaignManager.current?.party;
                if (party == null) return false;
                string scopeKey = exec.arguments != null && exec.arguments.Count >= 1 && !string.IsNullOrEmpty(exec.arguments[0])
                    ? exec.arguments[0] : "self";
                if (!TryResolveExecTargets(owner, scopeKey, out var partyTargets) || partyTargets == null || partyTargets.Count == 0)
                    return false;
                bool removedAny = false;
                for (int i = 0; i < partyTargets.Count; i++)
                {
                    var t = partyTargets[i];
                    if (t != null && party.HasMember(t.RefID))
                    {
                        party.RemoveFromParty(t);
                        removedAny = true;
                    }
                }
                return removedAny;
            }
            case Event.EventEntry.ExecutionType.SetPartyLeaveSnooze:
            {
                string scopeKey = exec.arguments != null && exec.arguments.Count >= 1 && !string.IsNullOrEmpty(exec.arguments[0])
                    ? exec.arguments[0] : "self";
                int minutes = 45;
                if (exec.arguments != null && exec.arguments.Count >= 2
                    && int.TryParse(exec.arguments[1], out var parsedMin) && parsedMin > 0)
                    minutes = parsedMin;
                if (!TryResolveExecTargets(owner, scopeKey, out var snoozeTargets) || snoozeTargets == null || snoozeTargets.Count == 0)
                    return false;
                int hours = minutes / 60;
                int mins = minutes % 60;
                for (int i = 0; i < snoozeTargets.Count; i++)
                {
                    snoozeTargets[i]?.Relationships?.BehaviorCooldown("party_leave_snooze", hours, mins);
                }
                return true;
            }
            case Event.EventEntry.ExecutionType.SetDeepTalkAtmosphere:
            {
                string targetKey = exec.arguments != null && exec.arguments.Count >= 1 && !string.IsNullOrEmpty(exec.arguments[0])
                    ? exec.arguments[0] : "target";
                string otherKey = exec.arguments != null && exec.arguments.Count >= 2 && !string.IsNullOrEmpty(exec.arguments[1])
                    ? exec.arguments[1] : "self";
                int minutes = RelationshipManager.DeepTalkAtmosphereDefaultMinutes;
                if (exec.arguments != null && exec.arguments.Count >= 3
                    && int.TryParse(exec.arguments[2], out var parsedMin) && parsedMin > 0)
                    minutes = parsedMin;
                if (!TryResolveExecTargets(owner, targetKey, out var dtTargets) || dtTargets == null || dtTargets.Count == 0)
                    return false;
                if (!TryResolveExecTargets(owner, otherKey, out var dtOthers) || dtOthers == null || dtOthers.Count == 0 || dtOthers[0] == null)
                    return false;
                var other = dtOthers[0];
                for (int i = 0; i < dtTargets.Count; i++)
                {
                    dtTargets[i]?.Relationships?.SetDeepTalkAtmosphere(other, minutes);
                }
                return true;
            }
            case Event.EventEntry.ExecutionType.SetIntimidatedPressure:
            {
                string targetKey = exec.arguments != null && exec.arguments.Count >= 1 && !string.IsNullOrEmpty(exec.arguments[0])
                    ? exec.arguments[0] : "target";
                string otherKey = exec.arguments != null && exec.arguments.Count >= 2 && !string.IsNullOrEmpty(exec.arguments[1])
                    ? exec.arguments[1] : "self";
                int minutes = RelationshipManager.IntimidatedPressureDefaultMinutes;
                if (exec.arguments != null && exec.arguments.Count >= 3
                    && int.TryParse(exec.arguments[2], out var parsedMin) && parsedMin > 0)
                    minutes = parsedMin;
                if (!TryResolveExecTargets(owner, targetKey, out var ipTargets) || ipTargets == null || ipTargets.Count == 0)
                    return false;
                if (!TryResolveExecTargets(owner, otherKey, out var ipOthers) || ipOthers == null || ipOthers.Count == 0 || ipOthers[0] == null)
                    return false;
                var other = ipOthers[0];
                for (int i = 0; i < ipTargets.Count; i++)
                {
                    ipTargets[i]?.Relationships?.SetIntimidatedPressure(other, minutes);
                }
                return true;
            }
            case Event.EventEntry.ExecutionType.ForceRefreshAttitude:
            {
                string targetKey = exec.arguments != null && exec.arguments.Count >= 1 && !string.IsNullOrEmpty(exec.arguments[0])
                    ? exec.arguments[0] : "target";
                if (!TryResolveExecTargets(owner, targetKey, out var attTargets) || attTargets == null || attTargets.Count == 0)
                    return false;
                for (int i = 0; i < attTargets.Count; i++)
                {
                    attTargets[i]?.Relationships?.SelectAttitude(false);
                }
                return true;
            }
            case Event.EventEntry.ExecutionType.AddMoodletMemory:
            {
                if (exec.arguments == null || exec.arguments.Count < 5) return false;
                if (!TryResolveExecTargets(owner, exec.arguments[0], out var memTargets) || memTargets == null || memTargets.Count == 0)
                    return false;
                if (!TryResolveExecTargets(owner, exec.arguments[1], out var memOthers) || memOthers == null || memOthers.Count == 0 || memOthers[0] == null)
                    return false;
                if (!float.TryParse(exec.arguments[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float moodDelta))
                    return false;
                if (!float.TryParse(exec.arguments[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float stressDelta))
                    return false;
                string descKey = exec.arguments[4];
                var other = memOthers[0];
                for (int i = 0; i < memTargets.Count; i++)
                {
                    var t = memTargets[i];
                    if (t == null || t.Memory == null) continue;
                    string desc = LocalizeDictionary.QueryThenParse(descKey)
                        .Replace("$target$", other.CallName)
                        .Replace("$self$", t.CallName);
                    var mem = new MemInstance(
                        new List<int> { other.RefID },
                        new List<string>(),
                        "", -1, other.RefID, false,
                        moodDelta < 0 || stressDelta < 0 ? Memory_Response.Refuse : Memory_Response.Accept,
                        Memory_Attitude.Neutral, desc);
                    mem.AddMoodletScore(moodDelta, stressDelta, 0f);
                    t.Memory.AddEntry(mem, new List<string> { "forbidMerge" });
                }
                return true;
            }
            case Event.EventEntry.ExecutionType.PopulateGiftOptions:
            {
                if (exec.arguments == null || exec.arguments.Count < 1 || string.IsNullOrEmpty(exec.arguments[0])) return false;
                string storeKey = exec.arguments[0];
                string selectedItemKey = exec.arguments.Count >= 2 && !string.IsNullOrEmpty(exec.arguments[1])
                    ? exec.arguments[1] : "giftItemID";
                int maxCount = 6;
                if (exec.arguments.Count >= 3 && int.TryParse(exec.arguments[2], out var parsedMax) && parsedMax > 0)
                    maxCount = parsedMax;

                var options = new List<Event.EventEntry.Options>();
                owner.StoredOptions[storeKey] = options;

                var giver = owner.Self ?? scr_System_CampaignManager.current?.Player;
                if (giver == null) return true;

                var invs = CollectPlayerGiftInventories(giver);
                var countsByID = new Dictionary<string, int>();
                var orderedIDs = new List<string>();
                for (int invIdx = 0; invIdx < invs.Count; invIdx++)
                {
                    var contents = invs[invIdx]?.Contents;
                    if (contents == null) continue;
                    for (int i = 0; i < contents.Count; i++)
                    {
                        var inst = contents[i];
                        if (inst == null || inst.markForDelete || inst.Count < 1 || string.IsNullOrEmpty(inst.BaseID)) continue;
                        var baseItem = inst.Base;
                        if (!IsGiftableItem(baseItem)) continue;
                        if (countsByID.ContainsKey(inst.BaseID))
                        {
                            countsByID[inst.BaseID] += inst.Count;
                        }
                        else
                        {
                            countsByID[inst.BaseID] = inst.Count;
                            orderedIDs.Add(inst.BaseID);
                        }
                    }
                }

                var itemsIndex = scr_System_Serializer.current?.MasterList?.Items;
                int added = 0;
                for (int i = 0; i < orderedIDs.Count && added < maxCount; i++)
                {
                    string itemID = orderedIDs[i];
                    var baseItem = itemsIndex?.GetByID(itemID);
                    if (baseItem == null) continue;
                    int count = countsByID[itemID];
                    string displayName = baseItem.DisplayName;
                    string capturedID = itemID;
                    string capturedName = displayName;
                    options.Add(new Event.EventEntry.Options()
                    {
                        option = $"{displayName} (x{count})",
                        onSelect = ev =>
                        {
                            ev.AppendStrings[selectedItemKey] = new List<string> { capturedID };
                            ev.AppendStrings["giftItemName"] = new List<string> { capturedName };
                        }
                    });
                    added++;
                }
                return true;
            }
            case Event.EventEntry.ExecutionType.GiveGiftItem:
            {
                string giverKey = exec.arguments != null && exec.arguments.Count >= 1 && !string.IsNullOrEmpty(exec.arguments[0])
                    ? exec.arguments[0] : "self";
                string targetKey = exec.arguments != null && exec.arguments.Count >= 2 && !string.IsNullOrEmpty(exec.arguments[1])
                    ? exec.arguments[1] : "target";
                string selectedItemKey = exec.arguments != null && exec.arguments.Count >= 3 && !string.IsNullOrEmpty(exec.arguments[2])
                    ? exec.arguments[2] : "giftItemID";

                if (!TryResolveExecTargets(owner, giverKey, out var givers) || givers == null || givers.Count == 0 || givers[0] == null)
                    return false;
                if (!TryResolveExecTargets(owner, targetKey, out var giftTargets) || giftTargets == null || giftTargets.Count == 0 || giftTargets[0] == null)
                    return false;
                var giver = givers[0];
                var target = giftTargets[0];

                string itemID = GetFirstAppendString(owner, selectedItemKey);
                if (string.IsNullOrEmpty(itemID)) return false;

                var baseItem = scr_System_Serializer.current?.MasterList?.Items?.GetByID(itemID);
                if (!IsGiftableItem(baseItem)) return false;

                var invs = CollectPlayerGiftInventories(giver);
                FactionInventory sourceInv = null;
                var reqEntry = new ItemEntry(itemID, "", 1, false);
                for (int i = 0; i < invs.Count; i++)
                {
                    if (invs[i] != null && invs[i].HasRequiredItems(reqEntry, 1))
                    {
                        sourceInv = invs[i];
                        break;
                    }
                }
                if (sourceInv == null) return false;

                var removed = sourceInv.RemoveItem(itemID, 1);
                if (removed == null || removed.Count == 0) return false;
                var recycler = scr_System_CampaignManager.current?.Recycler;
                if (recycler != null) recycler.AddItem(removed);

                int pref = target.Template != null ? target.Template.EvaluateItemPreference(baseItem) : 0;
                string reactionKey;
                float goodwillDelta = 0f, trustDelta = 0f, badwillDelta = 0f;
                float moodDelta = 0f, stressDelta = 0f;
                string memLocKey;

                if (pref >= 2)
                {
                    reactionKey = "Gift_Loved";
                    goodwillDelta = 15f;
                    trustDelta = 6f;
                    moodDelta = 2f;
                    stressDelta = 1f;
                    memLocKey = "mem_gift_loved";
                }
                else if (pref == 1)
                {
                    reactionKey = "Gift_Liked";
                    goodwillDelta = 8f;
                    trustDelta = 3f;
                    moodDelta = 1f;
                    stressDelta = 1f;
                    memLocKey = "mem_gift_liked";
                }
                else if (pref < 0)
                {
                    reactionKey = "Gift_Disliked";
                    goodwillDelta = -2f;
                    badwillDelta = 3f;
                    moodDelta = -1f;
                    stressDelta = 0f;
                    memLocKey = "mem_gift_disliked";
                }
                else
                {
                    reactionKey = "Gift_Neutral";
                    goodwillDelta = 3f;
                    trustDelta = 1f;
                    moodDelta = 1f;
                    stressDelta = 0f;
                    memLocKey = "mem_gift_neutral";
                }

                owner.AppendStrings["giftReactionKey"] = new List<string> { reactionKey };
                owner.AppendStrings["giftItemName"] = new List<string> { baseItem.DisplayName };

                if (target.Relationships != null)
                {
                    if (goodwillDelta != 0f)
                        target.Relationships.IncreaseRelationshipWith(giver.RefID, RelationshipScoreType.Goodwill, goodwillDelta, owner.message.exp, silent: false);
                    if (trustDelta != 0f)
                        target.Relationships.IncreaseRelationshipWith(giver.RefID, RelationshipScoreType.Trust, trustDelta, owner.message.exp, silent: false);
                    if (badwillDelta != 0f)
                        target.Relationships.IncreaseRelationshipWith(giver.RefID, RelationshipScoreType.Badwill, badwillDelta, owner.message.exp, silent: false);

                    var rel = target.Relationships.FindRelationshipWith(giver);
                    if (rel != null)
                        target.Relationships.SetKojoVariable(true, rel, "gift_given_today", 1);
                }

                if (target.Memory != null && (moodDelta != 0f || stressDelta != 0f))
                {
                    string desc = LocalizeDictionary.QueryThenParse(memLocKey)
                        .Replace("$target$", giver.CallName)
                        .Replace("$item$", baseItem.DisplayName);
                    var mem = new MemInstance(
                        new List<int> { giver.RefID },
                        new List<string>(),
                        "", -1, giver.RefID, false,
                        pref < 0 ? Memory_Response.Refuse : Memory_Response.Accept,
                        Memory_Attitude.Neutral, desc);
                    mem.AddMoodletScore(moodDelta, stressDelta, 0f);
                    target.Memory.AddEntry(mem, new List<string> { "forbidMerge" });
                }

                return true;
            }
            default: return true;

        }
    }

    static bool HasShowerExpellableContents(Character_Trainable c)
    {
        if (c == null || c.Body == null) return false;
        foreach (var part in c.Body.Internals)
        {
            if (part == null) continue;
            bool fullOrifice = part.hasTag("mouth") || part.hasTag("vagina") || part.hasTag("anus");
            if (fullOrifice && part.WouldDeflate(true)) return true;
            if (part.WouldDeflate(false)) return true;
        }
        return false;
    }

    static string GetFirstAppendString(EventInstance owner, string key)
    {
        if (owner == null || string.IsNullOrEmpty(key)) return "";
        return owner.AppendStrings.TryGetValue(key, out var list) && list != null && list.Count > 0 ? list[0] : "";
    }

    static readonly HashSet<string> NonGiftableItemTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "item_money", "quest", "quest_item", "do_not_use", "do_not_sell",
        "hidden", "trash", "wardrobe_only", "furniture_packed",
        "equipment_discarded", "noFactionReq", "item_recorder", "item_records",
        "allow_remote_communication"
    };

    static bool IsGiftableItem(Item_Base item)
    {
        if (item == null || string.IsNullOrEmpty(item.ID)) return false;
        if (item.ID.StartsWith("currency_", StringComparison.OrdinalIgnoreCase)) return false;
        if (item.Tags != null)
        {
            for (int i = 0; i < item.Tags.Count; i++)
                if (NonGiftableItemTags.Contains(item.Tags[i])) return false;
        }
        return true;
    }

    static List<FactionInventory> CollectPlayerGiftInventories(Character_Trainable giver)
    {
        var result = new List<FactionInventory>(3);
        var fm = giver?.FactionManager;
        if (fm == null) return result;

        void TryAdd(I_IsJobGiver fac)
        {
            if (fac == null || !fac.isPlayerFaction || fac.Inventory == null) return;
            if (!result.Contains(fac.Inventory)) result.Add(fac.Inventory);
        }

        TryAdd(fm.CurrentActiveParty);
        TryAdd(fm.CurrentlyActiveFaction);
        TryAdd(fm.Faction_Home);
        return result;
    }

    static Manageable ResolveApprovalFactionArg(EventInstance owner, string arg)
    {
        if (string.IsNullOrEmpty(arg)) return null;
        string id = arg.StartsWith("$") ? GetFirstAppendString(owner, arg.Substring(1)) : arg;
        if (string.IsNullOrEmpty(id)) return null;
        return scr_System_CampaignManager.current?.FindFactionByID(id);
    }

    static void InvokeEventCallback(EventInstance owner, string callbackKey)
    {
        if (owner == null || !owner.FunctionCalls.TryGetValue(callbackKey, out var calls) || calls == null) return;
        for (int i = 0; i < calls.Count; i++) calls[i]?.Invoke();
    }

    // ── MIA snapshot / body state helpers (conditions + StoreMIAExperienceGain). Plain data only, so they also work on
    // the detached snapshot copy (Character_Trainable.MIASnapshot). ──

    /// <summary> current experience count - count in her MIA snapshot. False without a snapshot. </summary>
    public static bool TryGetMIAExperienceGain(Character_Trainable c, string expID, out int gained)
    {
        gained = 0;
        var before = c == null ? null : c.MIASnapshot;
        if (before == null || string.IsNullOrEmpty(expID)) return false;
        c.Skills.FinalizeExperience();
        gained = c.Skills.GetExperienceLevel(expID) - before.Skills.GetExperienceLevel(expID);
        return true;
    }

    /// <summary> body internals matching bodyTag (a tag of the internal's def, e.g. vagina / anus / mouth, or its def ID) </summary>
    static List<BodyInternal_Instance> FindInternals(Character_Trainable c, string bodyTag)
    {
        var result = new List<BodyInternal_Instance>();
        if (c == null || c.Body == null || string.IsNullOrEmpty(bodyTag)) return result;
        foreach (var part in c.Body.Internals)
        {
            if (part == null || part.Base == null) continue;
            if (part.Base.ID == bodyTag || part.Base.tags.Contains(bodyTag)) result.Add(part);
        }
        return result;
    }

    /// <summary> every matching internal that can lose its virginity still has it; false if none can </summary>
    public static bool IsVirginAt(Character_Trainable c, string bodyTag)
    {
        var parts = FindInternals(c, bodyTag).FindAll(x => x.CanLoseVirginity);
        return parts.Count > 0 && parts.TrueForAll(x => x.IsVirgin);
    }

    public static bool IsPregnantAny(Character_Trainable c)
    {
        if (c == null || c.Body == null) return false;
        foreach (var part in c.Body.Internals) if (part != null && part.isPregnant) return true;
        return false;
    }

    internal static bool Kidnap(List<Character_Trainable> victims, Manageable_Party victimsFaction, List<Character_Trainable> kidnappers, Manageable_Party kidnapLoc, string kidnapExpID, MemberType status, string kidnapMessage,
        List<string> featureKeywords = null, bool replaceFeatures = false, int? progressBudget = null)
    {
        if (progressBudget < 0) return false;
        if (kidnapLoc == null || kidnapLoc.MainExit == null) return false;

        ExpeditionInstance kidnapExp = scr_System_CampaignManager.current.CreateExpedition(kidnapExpID, featureKeywords, replaceFeatures);
        if (kidnapExp == null) return false;   // unknown expedition ID (CreateExpedition already logged it)
        if (progressBudget.HasValue) kidnapExp.SetMaxExplorationRate(progressBudget.Value);
        kidnapLoc.SetExpedition(kidnapExp);
        kidnapLoc.ForceStartExpedition(false, preserveResults: true);
        kidnapLoc.FactionDisplayName = kidnapExp.Base.DisplayName;

        bool isLockedTransfer = false;
        var stringmsg = LocalizeDictionary.QueryThenParse("ui_management_expeditionJob_notifyMemoryKidnapped");
        var kdnpmsg = LocalizeDictionary.QueryThenParse(kidnapMessage).Replace("$names$", "");

        // victimsFaction null = victims taken without a source party (CharaMIA on a character at home)
        bool kidnapExtra = victimsFaction != null;
        List<Character_Trainable> victims_extra = new List<Character_Trainable>();
        if (victimsFaction != null)
        {
            // source is an MIA (non-player) party: every other captive goes along regardless of MemberType, except
            // the hidden kidnappers and temporary actors (left for the hourly CleanupDetection)
            bool fromMIAParty = !victimsFaction.isPlayerFaction;
            foreach (var i in victimsFaction.ManagedChara)
            {
                if (i == null || victims.Contains(i)) continue;
                if (fromMIAParty)
                {
                    if (victimsFaction.GetMemberType(i).isHidden) continue;   // captors, not team members
                    if (victimsFaction.isMember(i)) kidnapExtra = false;
                    else if (!i.isTemporaryActor) victims_extra.Add(i);
                }
                else if (victimsFaction.isPrisoner(i)) victims_extra.Add(i);
                else if (victimsFaction.isMember(i)) kidnapExtra = false;
            }
        }

        if (kidnapExtra && victims_extra.Count > 0)
        {
            victims.AddRange(victims_extra);
            Debug.Log("all team members kidnapped, adding extra prisoners");
        }
        foreach (var i in victims)
        {
            // homecoming "how she changed": a copy of her as she was, taken on the first kidnap only (MIA -> MIA keeps it),
            // and only for expeditions that have a homecoming (Expedition.returnEventID)
            if (!string.IsNullOrEmpty(kidnapExp.Base.returnEventID) && !i.FactionManager.isPartyLocked && !i.isTemporaryActor)
                i.TakeMIASnapshot(kidnapExpID);

            //Debug.Log($"Kidnap message {i.CallName} {finalMSG}");
            var mem = i.Memory.AddEntryMSG(stringmsg.Replace("$message$", kdnpmsg).Replace("$partyJob$", i.CurrentJob == null ? "" : i.CurrentJob.GetJobDescription(i.RefID)), new List<string>() { "forbidMerge","important" });
            mem.disableRoomName = true;

            // MIA wardrobe: what the victim wears when taken becomes their outfit in the kidnappers' party (NPCs - the
            // player is never auto-changed back after a rescue)
            bool snapshotOutfit = i != scr_System_CampaignManager.current.Player && i.Wardrobe != null;
            var mia = snapshotOutfit ? OutfitUtility.SnapshotWorn(i) : null;

            i.ChangeCurrentJob(null);
            scr_System_CampaignManager.current.MoveCharacterTo(i, kidnapLoc.MainExit);
            if (!i.FactionManager.isPartyLocked)
            {
                var activeParty = i.FactionManager.CurrentActiveParty;
                if (activeParty != null) activeParty.NotifyCharaKidnapped(i, kidnapLoc, true);
                // no party to relay it (taken from home): record the kidnap time on the home factions directly
                // (Manageable.NotifyCharaKidnapped keeps an already recorded time)
                else foreach (var home in i.FactionManager.HomeFactions) home.NotifyCharaKidnapped(i);
            }
            else if (i.FactionManager.CurrentActiveParty == victimsFaction) isLockedTransfer = true;
            i.FactionManager.AddToParty(kidnapLoc, status, false, true);

            // put on right away (looks the same - the worn items become the party's virtual pieces, the own clothes stay
            // in the inventory and come back on after the rescue)
            if (snapshotOutfit)
            {
                kidnapLoc.SetOutfit(i, mia);
                i.Wardrobe.ApplyOutfit(kidnapLoc.GetOutfit(i));
            }
        }

        foreach (var i in kidnappers)
        {
            if (victimsFaction != null) victimsFaction.RemoveFromFaction(i);
            scr_System_CampaignManager.current.MoveCharacterTo(i, kidnapLoc.MainExit);
            kidnapLoc.AddToFaction(i, FactionUtility.MemberType_Hidden);
        }

        Debug.Log($"Starting new Exploration {kidnapExpID} exist? {kidnapExp != null} job exist? {kidnapLoc.Job != null} expexist? {kidnapLoc.Job != null && kidnapLoc.Job.Expedition != null}\nEndresult jobname {kidnapLoc.Job.DisplayName} jobref {kidnapLoc.Job.RefID} expref {kidnapLoc.Job.Expedition.RefID} roomref {kidnapLoc.Room.RefID} roomname {kidnapLoc.Room.DisplayName}");
        if (victimsFaction != null && isLockedTransfer)
        {
            victimsFaction.Job.DumpLogInto(kidnapLoc.Job);
        }
        // The caller starts the begin event after recording the arrival, with the complete transferred roster.
        return true;
    }
}

