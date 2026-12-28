using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Interactive ejaculation destination selection (OnEjaculate), condom keep/remove choice,
/// unified oral cum branching (forced deepthroat / willing deepthroat / swallow / hold / spit),
/// first-creampie / first-oral detection, narration, and partner kojo (OnEjaculate).
/// </summary>
public static class EjaculationUtility
{
    public const string EventID = "OnEjaculate";
    public const string TargetsKey = "cumTargets";

    public enum OralOutcome
    {
        None,
        ForcedSwallow,
        WillingSwallow,
        Swallow,
        Hold,
        Spit,
        Unaware
    }

    sealed class EjacContext
    {
        public Character_Trainable shooterOwner;
        public BodyInternal_Instance climaxPart;
        public BodyInternal_Instance shooter;
        public Item_Instance cum;
        public float cumAmount;
        public List<string> selfTag;
        public TraceSource cumTraceSource;
        public Item_Instance wornCondom;
        public BodyInternal_Instance defaultContainer;
        public List<Character_Trainable> partners;
        public bool delivered;
        public Character_Trainable chosenPartner;
        public string narration = "";
        public string kojoText = "";
    }

    public static void HandleEjaculation(
        Character_Trainable shooterOwner,
        BodyInternal_Instance climaxPart,
        BodyInternal_Instance shooter,
        Item_Instance cum,
        float cumAmount,
        List<string> selfTag,
        MessageCollect message,
        ExperienceLog exp)
    {
        if (shooterOwner == null || shooter == null || cum == null) return;

        var wornCondom = SingleUseEquipUtility.GetWornContainer(shooter);
        var defaultContainer = FindDefaultContainer(shooter);
        var partners = CollectReachablePartners(shooterOwner, shooter, defaultContainer);

        var ctx = new EjacContext
        {
            shooterOwner = shooterOwner,
            climaxPart = climaxPart,
            shooter = shooter,
            cum = cum,
            cumAmount = cumAmount,
            selfTag = selfTag != null ? new List<string>(selfTag) : new List<string>(),
            cumTraceSource = TraceSource.FromCum(cum as Item_Instance_Cum),
            wornCondom = wornCondom,
            defaultContainer = defaultContainer,
            partners = partners
        };

        bool isPlayerShooter = shooterOwner.RefID == 0;
        bool canPopup = isPlayerShooter
            && partners.Count > 0
            && shooterOwner.canAct
            && !shooterOwner.isSleeping
            && !shooterOwner.isTimeStopped
            && !shooterOwner.Stats.isConsciousnessUnconscious
            && scr_UpdateHandler.current?.EventHandler != null;

        if (canPopup && LaunchPlayerEjaculateEvent(ctx))
            return;

        // Immediate resolution for NPC shooters, solo player, or fallback if event failed to start
        DeliverDefault(ctx, exp, message, out bool deferPlayerOralChoice);
        if (deferPlayerOralChoice)
        {
            LaunchPlayerOralRecipientEvent(ctx);
        }
        else if (message != null)
        {
            LogImmediateNarrationAndKojo(ctx, message);
        }
    }

    static BodyInternal_Instance FindDefaultContainer(BodyInternal_Instance shooter)
    {
        if (shooter?.LastInteactedRefs == null) return null;
        var possible = shooter.LastInteactedRefs.FindAll(x => x != null && x.canContain);
        if (possible.Count == 0) return null;
        var notFull = possible.FindAll(x => !x.containsOverCapacity);
        return notFull.Count > 0 ? Utility.GetRandomElement(notFull) : Utility.GetRandomElement(possible);
    }

    static List<Character_Trainable> CollectReachablePartners(
        Character_Trainable shooterOwner,
        BodyInternal_Instance shooter,
        BodyInternal_Instance defaultContainer)
    {
        var list = new List<Character_Trainable>();
        void Add(Character_Trainable c)
        {
            if (c != null && c != shooterOwner && !c.Deleted && !list.Contains(c)) list.Add(c);
        }

        if (defaultContainer?.Owner != null) Add(defaultContainer.Owner);
        if (shooter?.LastInteactedRefs != null)
        {
            for (int i = 0; i < shooter.LastInteactedRefs.Count; i++)
                Add(shooter.LastInteactedRefs[i]?.Owner);
        }
        if (shooterOwner.CurrentJob is Job_Sex_Group scene && scene.actorRefID != null)
        {
            var cm = scr_System_CampaignManager.current;
            for (int i = 0; i < scene.actorRefID.Count; i++)
                Add(cm?.FindInstanceByID(scene.actorRefID[i]));
        }
        return list;
    }

    static bool LaunchPlayerEjaculateEvent(EjacContext ctx)
    {
        var ev = new EventInstance(ctx.shooterOwner, EventID, "");
        if (ctx.wornCondom != null)
        {
            ev.AppendStrings["hasCondom"] = new List<string> { "true" };
            ev.AppendStrings["condom"] = new List<string> { ctx.wornCondom.DisplayName };
        }

        ev.FunctionCalls["deliver_default"] = new List<Action>
        {
            () =>
            {
                if (ctx.delivered) return;
                var exp = new ExperienceLog();
                DeliverDefault(ctx, exp, null, out _);
                ApplyEventResults(ev, ctx, exp);
            }
        };

        ev.FunctionCalls["keep_condom_build_targets"] = new List<Action>
        {
            () => BuildTargetOptions(ev, ctx)
        };

        ev.FunctionCalls["remove_condom_build_targets"] = new List<Action>
        {
            () =>
            {
                if (ctx.wornCondom != null)
                {
                    ctx.shooterOwner.UnequipItem(ctx.wornCondom.RefID, takenOffBySelf: true);
                    ctx.wornCondom = null;
                }
                BuildTargetOptions(ev, ctx);
            }
        };

        BuildTargetOptions(ev, ctx);

        if (!scr_UpdateHandler.current.EventHandler.StartEvent(ev, false))
            return false;

        return true;
    }

    static void BuildTargetOptions(EventInstance ev, EjacContext ctx)
    {
        var options = new List<Event.EventEntry.Options>();
        bool hasCondom = ctx.wornCondom != null;
        var defContainer = ctx.defaultContainer;
        var defPartner = defContainer?.Owner ?? (ctx.partners.Count > 0 ? ctx.partners[0] : null);

        // 1. Default option (current location)
        string defaultLabel;
        if (hasCondom)
        {
            if (defContainer != null && defPartner != null && defPartner != ctx.shooterOwner)
                defaultLabel = LocalizeDictionary.QueryThenParse("event_OnEjaculate_opt_default_condom_in")
                    .Replace("$name$", defPartner.FirstName)
                    .Replace("$organ$", defContainer.DisplayName);
            else
                defaultLabel = LocalizeDictionary.QueryThenParse("event_OnEjaculate_opt_default_condom");
        }
        else if (defContainer != null && defPartner != null && defPartner != ctx.shooterOwner)
        {
            defaultLabel = LocalizeDictionary.QueryThenParse("event_OnEjaculate_opt_default_in")
                .Replace("$name$", defPartner.FirstName)
                .Replace("$organ$", defContainer.DisplayName);
        }
        else
        {
            defaultLabel = LocalizeDictionary.QueryThenParse("event_OnEjaculate_opt_default_ground");
        }

        options.Add(new Event.EventEntry.Options
        {
            option = defaultLabel,
            isDefaultCancel = true,
            boundTarget = defPartner,
            onSelect = optEv =>
            {
                if (ctx.delivered) return;
                var exp = new ExperienceLog();
                DeliverDefault(ctx, exp, null, out _);
                ApplyEventResults(ev, ctx, exp);
            }
        });

        // 2. Partner targets: mouth + AllowTraces body parts
        for (int pIdx = 0; pIdx < ctx.partners.Count; pIdx++)
        {
            var partner = ctx.partners[pIdx];
            if (partner?.Body == null) continue;

            // Mouth option (unless default is already this partner's mouth)
            var mouth = FindMouthInternal(partner);
            if (mouth != null && mouth != defContainer)
            {
                var capturedPartner = partner;
                var capturedMouth = mouth;
                string mouthKey = hasCondom ? "event_OnEjaculate_opt_condom_mouth" : "event_OnEjaculate_opt_mouth";
                options.Add(new Event.EventEntry.Options
                {
                    option = LocalizeDictionary.QueryThenParse(mouthKey).Replace("$name$", capturedPartner.FirstName),
                    boundTarget = capturedPartner,
                    onSelect = optEv =>
                    {
                        if (ctx.delivered) return;
                        var exp = new ExperienceLog();
                        if (ctx.wornCondom != null)
                            DeliverCondomAt(ctx, capturedPartner, "ejac_mouth", "event_OnEjaculate_narr_condom_mouth", exp);
                        else
                            DeliverOral(ctx, capturedMouth, exp, out _);
                        ApplyEventResults(ev, ctx, exp);
                    }
                });
            }

            // Major AllowTraces external body parts (deduplicated by DisplayName so L/R limbs don't appear twice)
            if (partner.Body.Body != null)
            {
                var groups = new List<(string label, List<BodyPart_Instance> parts)>();
                for (int bIdx = 0; bIdx < partner.Body.Body.Count; bIdx++)
                {
                    var bp = partner.Body.Body[bIdx];
                    if (bp == null || !bp.AllowTraces) continue;
                    string label = bp.DisplayName;
                    int found = -1;
                    for (int g = 0; g < groups.Count; g++)
                        if (groups[g].label == label) { found = g; break; }
                    if (found < 0)
                        groups.Add((label, new List<BodyPart_Instance> { bp }));
                    else
                        groups[found].parts.Add(bp);
                }

                for (int g = 0; g < groups.Count; g++)
                {
                    var capturedPartner = partner;
                    var capturedParts = groups[g].parts;
                    string capturedLabel = groups[g].label;
                    string partKey = hasCondom ? "event_OnEjaculate_opt_condom_part" : "event_OnEjaculate_opt_part";
                    options.Add(new Event.EventEntry.Options
                    {
                        option = LocalizeDictionary.QueryThenParse(partKey)
                            .Replace("$name$", capturedPartner.FirstName)
                            .Replace("$part$", capturedLabel),
                        boundTarget = capturedPartner,
                        onSelect = _ =>
                        {
                            if (ctx.delivered) return;
                            var chosenPart = capturedParts.Count == 1 ? capturedParts[0] : Utility.GetRandomElement(capturedParts);
                            var exp = new ExperienceLog();
                            if (ctx.wornCondom != null)
                                DeliverCondomAt(ctx, capturedPartner, SurfaceTagForPart(chosenPart), "event_OnEjaculate_narr_condom_part", exp, chosenPart.DisplayName);
                            else
                                DeliverOntoBodyPart(ctx, capturedPartner, chosenPart, exp);
                            ApplyEventResults(ev, ctx, exp);
                        }
                    });
                }
            }
        }

        // 3. Pull out onto ground (if default wasn't already ground)
        if (hasCondom || defContainer != null)
        {
            options.Add(new Event.EventEntry.Options
            {
                option = LocalizeDictionary.QueryThenParse("event_OnEjaculate_opt_ground"),
                onSelect = _ =>
                {
                    if (ctx.delivered) return;
                    var exp = new ExperienceLog();
                    if (ctx.wornCondom != null)
                        DeliverCondomAt(ctx, defPartner, "ejac_ground", "event_OnEjaculate_narr_condom_ground", exp);
                    else
                        DeliverGround(ctx, exp);
                    ApplyEventResults(ev, ctx, exp);
                }
            });
        }

        ev.StoredOptions[TargetsKey] = options;
    }

    static void LaunchPlayerOralRecipientEvent(EjacContext ctx)
    {
        var recipient = ctx.defaultContainer?.Owner;
        if (recipient == null || recipient.RefID != 0 || scr_UpdateHandler.current?.EventHandler == null)
            return;

        var ev = new EventInstance(recipient, EventID, "oral_player_choice");
        ev.Targets["target"] = new List<Character_Trainable> { ctx.shooterOwner };
        ev.AppendStrings["shooter"] = new List<string> { ctx.shooterOwner.FirstName };

        ev.FunctionCalls["oral_swallow"] = new List<Action>
        {
            () =>
            {
                var exp = new ExperienceLog();
                recipient.SwallowInternal(true, "mouth", exp);
                ctx.narration = FormatNarration("event_OnEjaculate_narr_oral_swallow", ctx.shooterOwner, recipient, ctx.cumAmount);
                ev.AppendStrings["ejacNarration"] = new List<string> { ctx.narration };
                ev.message.exp.Accumulate(exp);
            }
        };
        ev.FunctionCalls["oral_hold"] = new List<Action>
        {
            () =>
            {
                ctx.narration = FormatNarration("event_OnEjaculate_narr_oral_hold", ctx.shooterOwner, recipient, ctx.cumAmount);
                ev.AppendStrings["ejacNarration"] = new List<string> { ctx.narration };
            }
        };
        ev.FunctionCalls["oral_spit"] = new List<Action>
        {
            () =>
            {
                SpitOutMouth(recipient, ctx);
                ctx.narration = FormatNarration("event_OnEjaculate_narr_oral_spit", ctx.shooterOwner, recipient, ctx.cumAmount);
                ev.AppendStrings["ejacNarration"] = new List<string> { ctx.narration };
            }
        };

        scr_UpdateHandler.current.EventHandler.StartEvent(ev, false);
    }

    static void ApplyEventResults(EventInstance ev, EjacContext ctx, ExperienceLog exp)
    {
        if (ctx.chosenPartner != null)
            ev.Targets["target"] = new List<Character_Trainable> { ctx.chosenPartner };
        if (!string.IsNullOrEmpty(ctx.narration))
            ev.AppendStrings["ejacNarration"] = new List<string> { ctx.narration };
        if (!string.IsNullOrEmpty(ctx.kojoText))
            ev.AppendStrings["ejacKojo"] = new List<string> { ctx.kojoText };
        if (exp != null)
            ev.message.exp.Accumulate(exp);
    }

    static void LogImmediateNarrationAndKojo(EjacContext ctx, MessageCollect message)
    {
        var room = ctx.shooterOwner?.CurrentRoom;
        var actors = new List<int> { ctx.shooterOwner.RefID };
        if (ctx.chosenPartner != null && !actors.Contains(ctx.chosenPartner.RefID))
            actors.Add(ctx.chosenPartner.RefID);

        if (!string.IsNullOrEmpty(ctx.narration))
        {
            var desc = new DescriptionCollector(ctx.narration, actors);
            message.AddMessage_After(desc, room);
        }
        if (!string.IsNullOrEmpty(ctx.kojoText) && ctx.chosenPartner != null)
        {
            var descKojo = new DescriptionCollector(ctx.kojoText, actors);
            message.AddMessage_After(descKojo, room);
        }
    }

    static void DeliverDefault(EjacContext ctx, ExperienceLog exp, MessageCollect message, out bool deferPlayerOralChoice)
    {
        deferPlayerOralChoice = false;
        if (ctx.delivered) return;

        if (ctx.wornCondom != null)
        {
            var partner = ctx.defaultContainer?.Owner ?? (ctx.partners.Count > 0 ? ctx.partners[0] : null);
            string locTag = ctx.defaultContainer == null ? "ejac_ground" : InternalLocationTag(ctx.defaultContainer);
            string narrKey = ctx.defaultContainer != null && partner != null && partner != ctx.shooterOwner
                ? "event_OnEjaculate_narr_condom_in"
                : "event_OnEjaculate_narr_condom";
            DeliverCondomAt(ctx, partner, locTag, narrKey, exp, ctx.defaultContainer?.DisplayName ?? "");
            return;
        }

        if (ctx.defaultContainer != null && ctx.defaultContainer.Owner != null && ctx.defaultContainer.Owner != ctx.shooterOwner)
        {
            if (ctx.defaultContainer.hasTag("mouth"))
                DeliverOral(ctx, ctx.defaultContainer, exp, out deferPlayerOralChoice);
            else
                DeliverInternal(ctx, ctx.defaultContainer, exp);
            return;
        }

        DeliverGround(ctx, exp);
    }

    static void DeliverCondomAt(EjacContext ctx, Character_Trainable partner, string locTag, string narrKey, ExperienceLog exp, string partDisplay = "")
    {
        ctx.delivered = true;
        ctx.chosenPartner = partner;
        var condom = ctx.wornCondom;
        condom?.Comp_Contents?.Add(ctx.cum);

        if (ctx.shooter.Base.wornContainerCumTraceRatio > 0)
            TraceUtility.Land(ctx.shooter, null, TraceUtility.CumTraceID, ctx.cumAmount * ctx.shooter.Base.wornContainerCumTraceRatio, ctx.cumTraceSource);

        exp.AppendClimaxMSG(ctx.shooterOwner.RefID, LocalizeDictionary.QueryThenParse("experience_sex_cumtainer_single")
            .Replace("$partname$", condom.DisplayName)
            .Replace("$amount$", ctx.cumAmount.ToString("N0")));
        exp.PrependClimaxMSG(ctx.shooterOwner.RefID, LocalizeDictionary.QueryThenParse("experience_sex_cumtainer_prepend"));

        if (partner == null || partner == ctx.shooterOwner)
        {
            var desc = LocalizeDictionary.QueryThenParse("ui_entry_memory_description_cum_condom").Replace("$amount$", ctx.cumAmount.ToString("N0"));
            var memSelf = new MemInstance(new List<int> { ctx.shooterOwner.RefID }, new List<string> { "" }, "", -1, -1, true, Memory_Response.Accept, Memory_Attitude.Like, desc);
            ctx.shooterOwner.Memory.AddEntry(memSelf, ctx.selfTag, -1, true);
            ctx.narration = FormatNarration(narrKey, ctx.shooterOwner, null, ctx.cumAmount, partDisplay, condom.DisplayName);
            return;
        }

        List<string> partnerTags = new List<string> { "condom" };
        UtilityEX.GetActorTag(ref partnerTags, partner);

        var descPartner = LocalizeDictionary.QueryThenParse("ui_entry_memory_description_creampie_condom")
            .Replace("$target$", ctx.shooterOwner.FirstName)
            .Replace("$amount$", ctx.cumAmount.ToString("N0"));
        var memPartner = new MemInstance(new List<int> { ctx.shooterOwner.RefID }, ctx.selfTag, "", -1, -1, false, Memory_Response.Accept, Memory_Attitude.Like, descPartner);
        partner.Memory.AddEntry(memPartner, partnerTags, -1, true);

        var descShooter = LocalizeDictionary.QueryThenParse("ui_entry_memory_description_cumOnto_condom")
            .Replace("$target$", partner.FirstName)
            .Replace("$amount$", ctx.cumAmount.ToString("N0"));
        var memShooter = new MemInstance(new List<int> { partner.RefID }, partnerTags, "", -1, -1, true, Memory_Response.Accept, Memory_Attitude.Like, descShooter);
        ctx.shooterOwner.Memory.AddEntry(memShooter, ctx.selfTag, -1, true);

        ctx.narration = FormatNarration(narrKey, ctx.shooterOwner, partner, ctx.cumAmount, partDisplay, condom.DisplayName);
        var tags = BuildKojoTags(ctx.shooterOwner, partner, "ejac_condom", locTag);
        ctx.kojoText = QueryEjaculateKojo(partner, ctx.shooterOwner, tags, exp);
    }

    static void DeliverInternal(EjacContext ctx, BodyInternal_Instance container, ExperienceLog exp)
    {
        ctx.delivered = true;
        var partner = container.Owner;
        ctx.chosenPartner = partner;

        bool isV = container.hasTag("vagina") || container.Base.sensitivityClassString == "V";
        bool isA = container.hasTag("anus") || container.Base.sensitivityClassString == "A";
        bool isFirstV = isV && partner?.Skills != null
            && partner.Skills.GetExperience("experience_sex_V_cum") <= 0f
            && partner.Skills.GetExperience("experience_sex_V_cum_total") <= 0f;
        bool isFirstA = isA && partner?.Skills != null
            && partner.Skills.GetExperience("experience_sex_A_cum") <= 0f
            && partner.Skills.GetExperience("experience_sex_A_cum_total") <= 0f;

        if (container.Base.penetratorCumTraceRatio > 0)
            TraceUtility.Land(ctx.shooter, null, TraceUtility.CumTraceID, ctx.cumAmount * container.Base.penetratorCumTraceRatio, ctx.cumTraceSource);

        var forbiddenIngestExperienceIDs = new HashSet<string>();
        if (!container.Ingest(ctx.cum, exp, true, forbiddenExperienceIDs: forbiddenIngestExperienceIDs))
        {
            scr_System_CampaignManager.current.Map.FindRoomByChara(ctx.shooterOwner.RefID)?.AddItem(ctx.cum);
            exp.AppendClimaxMSG(ctx.shooterOwner.RefID, LocalizeDictionary.QueryThenParse("experience_sex_cumtainer_none")
                .Replace("$amount$", $"{ctx.cum.Comp_Ingestible.amount.ToString("N0")}"));
        }

        exp.PrependClimaxMSG(ctx.shooterOwner.RefID, LocalizeDictionary.QueryThenParse("experience_sex_cumtainer_prepend"));
        partner?.Body?.NotifyInternalsContentChange();

        string key = "ui_entry_memory_description_cum_";
        List<string> containerTags = new List<string>(container.Base.tags) { "cum" };
        UtilityEX.GetActorTag(ref containerTags, partner);
        if (container.Sensitivity != "") containerTags.Add(container.Sensitivity);

        UtilityEX.CheckExperienceGainNoStimulate(partner, ctx.cumAmount, false, containerTags, new List<string>(), exp, forbiddenIngestExperienceIDs);

        bool withoutPermission = PermissionConsequences.Apply(partner, ctx.shooterOwner, forbiddenIngestExperienceIDs, ctx.cumAmount, containerTags, exp);

        var desc = LocalizeDictionary.QueryThenParse(withoutPermission ? "ui_entry_memory_description_creampie_nopermission" : "ui_entry_memory_description_creampie")
            .Replace("$target$", ctx.shooterOwner.FirstName)
            .Replace("$cum_verb$", LocalizeDictionary.QueryThenParse(key + container.Base.ID))
            .Replace("$amount$", ctx.cumAmount.ToString("N0"));

        var desc2 = LocalizeDictionary.QueryThenParse("ui_entry_memory_description_cumOnto")
            .Replace("$target$", partner.FirstName)
            .Replace("$cum_verb$", LocalizeDictionary.QueryThenParse(key + container.Base.ID))
            .Replace("$amount$", ctx.cumAmount.ToString("N0"));

        var memInst2 = new MemInstance(new List<int> { ctx.shooterOwner.RefID }, ctx.selfTag, "", -1, -1, false, Memory_Response.Accept, withoutPermission ? Memory_Attitude.Hate : Memory_Attitude.Like, desc);
        partner.Memory.AddEntry(memInst2, containerTags, -1, true);

        var memInst3 = new MemInstance(new List<int> { partner.RefID }, containerTags, "", -1, -1, true, Memory_Response.Accept, Memory_Attitude.Like, desc2);
        ctx.shooterOwner.Memory.AddEntry(memInst3, ctx.selfTag, -1, true);

        string narrKey = isFirstV ? "event_OnEjaculate_narr_first_vagina"
            : isFirstA ? "event_OnEjaculate_narr_first_anus"
            : isV ? "event_OnEjaculate_narr_vagina"
            : isA ? "event_OnEjaculate_narr_anus"
            : "event_OnEjaculate_narr_internal";
        ctx.narration = FormatNarration(narrKey, ctx.shooterOwner, partner, ctx.cumAmount, container.DisplayName);

        var tags = BuildKojoTags(ctx.shooterOwner, partner, isV ? "ejac_vagina" : isA ? "ejac_anus" : "ejac_internal");
        if (isFirstV) tags.Add("ejac_first_creampie_V");
        if (isFirstA) tags.Add("ejac_first_creampie_A");
        if (withoutPermission) tags.Add("ejac_nopermission");
        ctx.kojoText = QueryEjaculateKojo(partner, ctx.shooterOwner, tags, exp);
    }

    static void DeliverOral(EjacContext ctx, BodyInternal_Instance mouth, ExperienceLog exp, out bool deferPlayerOralChoice)
    {
        deferPlayerOralChoice = false;
        ctx.delivered = true;
        var partner = mouth.Owner;
        ctx.chosenPartner = partner;

        bool isFirstOral = partner?.Skills != null
            && partner.Skills.GetExperience("experience_sex_M_cum") <= 0f
            && partner.Skills.GetExperience("experience_sex_M_cum_total") <= 0f;

        if (mouth.Base.penetratorCumTraceRatio > 0)
            TraceUtility.Land(ctx.shooter, null, TraceUtility.CumTraceID, ctx.cumAmount * mouth.Base.penetratorCumTraceRatio, ctx.cumTraceSource);

        var forbidden = new HashSet<string>();
        if (!mouth.Ingest(ctx.cum, exp, true, forbiddenExperienceIDs: forbidden))
        {
            scr_System_CampaignManager.current.Map.FindRoomByChara(ctx.shooterOwner.RefID)?.AddItem(ctx.cum);
            exp.AppendClimaxMSG(ctx.shooterOwner.RefID, LocalizeDictionary.QueryThenParse("experience_sex_cumtainer_none")
                .Replace("$amount$", $"{ctx.cum.Comp_Ingestible.amount.ToString("N0")}"));
        }

        exp.PrependClimaxMSG(ctx.shooterOwner.RefID, LocalizeDictionary.QueryThenParse("experience_sex_cumtainer_prepend"));
        partner?.Body?.NotifyInternalsContentChange();

        string key = "ui_entry_memory_description_cum_";
        List<string> containerTags = new List<string>(mouth.Base.tags) { "cum" };
        UtilityEX.GetActorTag(ref containerTags, partner);
        if (mouth.Sensitivity != "") containerTags.Add(mouth.Sensitivity);

        UtilityEX.CheckExperienceGainNoStimulate(partner, ctx.cumAmount, false, containerTags, new List<string>(), exp, forbidden);

        bool forced = IsForcedOrCoerced(ctx.shooterOwner, partner);
        var desc = LocalizeDictionary.QueryThenParse(forced ? "ui_entry_memory_description_creampie_nopermission" : "ui_entry_memory_description_creampie")
            .Replace("$target$", ctx.shooterOwner.FirstName)
            .Replace("$cum_verb$", LocalizeDictionary.QueryThenParse(key + mouth.Base.ID))
            .Replace("$amount$", ctx.cumAmount.ToString("N0"));
        var desc2 = LocalizeDictionary.QueryThenParse("ui_entry_memory_description_cumOnto")
            .Replace("$target$", partner.FirstName)
            .Replace("$cum_verb$", LocalizeDictionary.QueryThenParse(key + mouth.Base.ID))
            .Replace("$amount$", ctx.cumAmount.ToString("N0"));

        var memPartner = new MemInstance(new List<int> { ctx.shooterOwner.RefID }, ctx.selfTag, "", -1, -1, false, Memory_Response.Accept, forced ? Memory_Attitude.Hate : Memory_Attitude.Like, desc);
        partner.Memory.AddEntry(memPartner, containerTags, -1, true);
        var memShooter = new MemInstance(new List<int> { partner.RefID }, containerTags, "", -1, -1, true, Memory_Response.Accept, Memory_Attitude.Like, desc2);
        ctx.shooterOwner.Memory.AddEntry(memShooter, ctx.selfTag, -1, true);

        // Determine oral cum branch
        OralOutcome outcome;
        if (!partner.canAct || partner.isSleeping || partner.isTimeStopped || partner.Stats.isConsciousnessUnconscious)
        {
            outcome = OralOutcome.Unaware;
        }
        else if (forced)
        {
            outcome = OralOutcome.ForcedSwallow;
            partner.SwallowInternal(true, "mouth", exp);
        }
        else if (partner.RefID == 0)
        {
            // Player is the non-forced recipient: let player choose swallow / hold / spit
            deferPlayerOralChoice = true;
            return;
        }
        else if (IsWillingDeepthroat(ctx.shooterOwner, partner))
        {
            outcome = OralOutcome.WillingSwallow;
            partner.SwallowInternal(true, "mouth", exp);
        }
        else
        {
            outcome = DecideStandardOralOutcome(ctx.shooterOwner, partner);
            if (outcome == OralOutcome.Swallow)
                partner.SwallowInternal(true, "mouth", exp);
            else if (outcome == OralOutcome.Spit)
                SpitOutMouth(partner, ctx);
        }

        string narrKey = outcome switch
        {
            OralOutcome.ForcedSwallow => "event_OnEjaculate_narr_oral_forced",
            OralOutcome.WillingSwallow => "event_OnEjaculate_narr_oral_willing",
            OralOutcome.Swallow => "event_OnEjaculate_narr_oral_swallow",
            OralOutcome.Hold => "event_OnEjaculate_narr_oral_hold",
            OralOutcome.Spit => "event_OnEjaculate_narr_oral_spit",
            _ => "event_OnEjaculate_narr_oral_unaware"
        };
        ctx.narration = FormatNarration(narrKey, ctx.shooterOwner, partner, ctx.cumAmount);

        string outcomeTag = outcome switch
        {
            OralOutcome.ForcedSwallow => "ejac_oral_forced_swallow",
            OralOutcome.WillingSwallow => "ejac_oral_willing_swallow",
            OralOutcome.Swallow => "ejac_oral_swallow",
            OralOutcome.Hold => "ejac_oral_hold",
            OralOutcome.Spit => "ejac_oral_spit",
            _ => "ejac_oral_unaware"
        };
        var tags = BuildKojoTags(ctx.shooterOwner, partner, "ejac_mouth", outcomeTag);
        if (isFirstOral) tags.Add("ejac_first_oral");
        ctx.kojoText = QueryEjaculateKojo(partner, ctx.shooterOwner, tags, exp);
    }

    static void DeliverOntoBodyPart(EjacContext ctx, Character_Trainable partner, BodyPart_Instance bodyPart, ExperienceLog exp)
    {
        ctx.delivered = true;
        ctx.chosenPartner = partner;

        TraceUtility.Land(bodyPart, null, TraceUtility.CumTraceID, ctx.cumAmount, ctx.cumTraceSource);

        exp.AppendClimaxMSG(ctx.shooterOwner.RefID, LocalizeDictionary.QueryThenParse("experience_sex_cumtainer_single")
            .Replace("$partname$", $"{partner.FirstName}{bodyPart.DisplayName}")
            .Replace("$amount$", ctx.cumAmount.ToString("N0")));
        exp.PrependClimaxMSG(ctx.shooterOwner.RefID, LocalizeDictionary.QueryThenParse("experience_sex_cumtainer_prepend"));

        string surfaceTag = SurfaceTagForPart(bodyPart);
        string narrKey = surfaceTag == "ejac_face" ? "event_OnEjaculate_narr_face"
            : surfaceTag == "ejac_breast" ? "event_OnEjaculate_narr_breast"
            : "event_OnEjaculate_narr_body";
        ctx.narration = FormatNarration(narrKey, ctx.shooterOwner, partner, ctx.cumAmount, bodyPart.DisplayName);

        var tags = BuildKojoTags(ctx.shooterOwner, partner, surfaceTag);
        ctx.kojoText = QueryEjaculateKojo(partner, ctx.shooterOwner, tags, exp);
    }

    static void DeliverGround(EjacContext ctx, ExperienceLog exp)
    {
        ctx.delivered = true;
        ctx.chosenPartner = ctx.partners.Count > 0 ? ctx.partners[0] : null;

        var groundRoom = scr_System_CampaignManager.current.Map.FindRoomByChara(ctx.shooterOwner.RefID);
        groundRoom?.AddItem(ctx.cum);
        exp.AppendClimaxMSG(ctx.shooterOwner.RefID, LocalizeDictionary.QueryThenParse("experience_sex_cumtainer_ground")
            .Replace("$room$", groundRoom != null ? groundRoom.DisplayNameShort : "")
            .Replace("$amount$", ctx.cumAmount.ToString("N0")));
        exp.PrependClimaxMSG(ctx.shooterOwner.RefID, LocalizeDictionary.QueryThenParse("experience_sex_cumtainer_prepend"));

        var desc = LocalizeDictionary.QueryThenParse("ui_entry_memory_description_cum")
            .Replace("$amount$", ctx.cumAmount.ToString("N0"));
        var memSelf = new MemInstance(new List<int> { ctx.shooterOwner.RefID }, new List<string> { "" }, "", -1, -1, true, Memory_Response.Accept, Memory_Attitude.Like, desc);
        ctx.shooterOwner.Memory.AddEntry(memSelf, ctx.selfTag, -1, true);

        ctx.narration = FormatNarration("event_OnEjaculate_narr_ground", ctx.shooterOwner, ctx.chosenPartner, ctx.cumAmount);
        if (ctx.chosenPartner != null)
        {
            var tags = BuildKojoTags(ctx.shooterOwner, ctx.chosenPartner, "ejac_ground");
            ctx.kojoText = QueryEjaculateKojo(ctx.chosenPartner, ctx.shooterOwner, tags, exp);
        }
    }

    static void SpitOutMouth(Character_Trainable recipient, EjacContext ctx)
    {
        if (recipient == null) return;
        recipient.DeflateInternal(null, "", "", "", fullDeflate: true, deleteObject: true, tagFilter: "mouth");
        // Small surface trace on head/face
        if (recipient.Body?.Body != null)
        {
            for (int i = 0; i < recipient.Body.Body.Count; i++)
            {
                var bp = recipient.Body.Body[i];
                if (bp != null && bp.AllowTraces && SurfaceTagForPart(bp) == "ejac_face")
                {
                    TraceUtility.Land(bp, null, TraceUtility.CumTraceID, Math.Max(0.5f, ctx.cumAmount * 0.2f), ctx.cumTraceSource);
                    break;
                }
            }
        }
    }

    static BodyInternal_Instance FindMouthInternal(Character_Trainable c)
    {
        if (c?.Body?.Internals == null) return null;
        for (int i = 0; i < c.Body.Internals.Count; i++)
        {
            var part = c.Body.Internals[i];
            if (part != null && part.hasTag("mouth") && part.canContain) return part;
        }
        return null;
    }

    static string InternalLocationTag(BodyInternal_Instance organ)
    {
        if (organ == null) return "ejac_ground";
        if (organ.hasTag("vagina") || organ.Base.sensitivityClassString == "V") return "ejac_vagina";
        if (organ.hasTag("anus") || organ.Base.sensitivityClassString == "A") return "ejac_anus";
        if (organ.hasTag("mouth") || organ.Base.sensitivityClassString == "M") return "ejac_mouth";
        return "ejac_internal";
    }

    static string SurfaceTagForPart(BodyPart_Instance bp)
    {
        if (bp?.Base == null) return "ejac_body";
        string id = bp.Base.ID ?? "";
        if (id.IndexOf("head", StringComparison.OrdinalIgnoreCase) >= 0
            || id.IndexOf("face", StringComparison.OrdinalIgnoreCase) >= 0) return "ejac_face";
        if (id.IndexOf("breast", StringComparison.OrdinalIgnoreCase) >= 0
            || id.IndexOf("chest", StringComparison.OrdinalIgnoreCase) >= 0) return "ejac_breast";
        return "ejac_body";
    }

    static bool IsForcedOrCoerced(Character_Trainable shooter, Character_Trainable partner)
    {
        if (partner == null) return false;
        if (partner.CurrentJob is Job_Sex_Group scene)
        {
            if (scene.isActorGettingRaped(partner.RefID)) return true;
            foreach (var ap in scene.OngoingPackages)
            {
                if (ap == null) continue;
                if (ap.targetCOM?.ID == "com_sex_oral_P_Force" || ap.targetCOM?.ID == "com_sex_oral_P_Force_deep")
                    if (ap.ReceiverRefs.Contains(partner.RefID)) return true;
            }
        }
        var stress = partner.Stats?.Stress;
        if (stress != null && stress.Severity < 0f)
        {
            if (shooter != null && partner.Relationships != null && partner.Relationships.BehaviorInCooldown($"intimidated_pressure_{shooter.RefID}"))
                return true;
            var att = partner.GetCurrentAttitude();
            if (att != null && (att.ID == "character_attitude_terrified" || att.ID == "character_attitude_afraid"))
                return true;
        }
        return false;
    }

    static bool IsWillingDeepthroat(Character_Trainable shooter, Character_Trainable partner)
    {
        if (partner == null || shooter == null) return false;
        var rel = partner.Relationships?.FindRelationshipWith(shooter);
        if (rel == null || rel.Badwill >= 50f) return false;
        float lust = partner.Stats?.Lust?.Severity ?? 0f;
        int mSkill = partner.GetSkill("skill_sensitivity_M")?.GetSkillLevel ?? 0;
        if (lust >= 2f && rel.Goodwill >= 40f) return true;
        if (rel.Desire >= 150f && lust >= 1f) return true;
        if (mSkill >= 2 && rel.Goodwill >= 60f) return true;
        return false;
    }

    static OralOutcome DecideStandardOralOutcome(Character_Trainable shooter, Character_Trainable partner)
    {
        var rel = partner?.Relationships?.FindRelationshipWith(shooter);
        float lust = partner?.Stats?.Lust?.Severity ?? 0f;
        if (rel != null && rel.Badwill >= 40f && rel.Fear < 80f && lust <= 0f)
            return OralOutcome.Spit;
        if (lust >= 1f || (rel != null && (rel.Goodwill >= 50f || rel.Fear >= 80f)))
            return OralOutcome.Swallow;
        return OralOutcome.Hold;
    }

    static List<string> BuildKojoTags(Character_Trainable shooter, Character_Trainable partner, params string[] extra)
    {
        var tags = new List<string>();
        if (extra != null)
            for (int i = 0; i < extra.Length; i++)
                if (!string.IsNullOrEmpty(extra[i])) tags.Add(extra[i]);

        if (partner == null) return tags;
        if (partner.isTimeStopped) { tags.Add("ejac_unaware"); tags.Add("timestop"); }
        else if (partner.isSleeping || partner.Stats.isConsciousnessUnconscious) { tags.Add("ejac_unaware"); tags.Add("sleeping"); }
        if (IsForcedOrCoerced(shooter, partner)) tags.Add("ejac_coerced");
        return tags;
    }

    static string QueryEjaculateKojo(Character_Trainable partner, Character_Trainable shooter, List<string> selfTags, ExperienceLog expLog)
    {
        if (partner == null || !RelationshipManager.CanQueryKojo(partner)) return "";
        var rel = shooter == null ? null : partner.Relationships?.FindRelationshipWith(shooter);
        var kol = new KojoCollector(partner, "OnEjaculate");
        if (rel != null) kol.LoadRel(rel);
        if (selfTags != null) kol.SelfTags.AddRange(selfTags);
        if (rel?.Relationship_Personal != null) kol.TargetTags.Add(rel.Relationship_Personal.ID);
        Utility.DistinctInPlace(kol.SelfTags);
        Utility.DistinctInPlace(kol.TargetTags);
        kol.expLog = expLog;

        kol = partner.Relationships.GetKOJOMessage_Suffix(kol);
        if (kol == null || kol.collect == null) return "";
        var lines = new List<string>();
        kol.collect.DumpMessage(lines);
        string txt = string.Join("\n", lines);
        return string.IsNullOrWhiteSpace(txt) ? "" : txt;
    }

    static string FormatNarration(string key, Character_Trainable shooter, Character_Trainable partner, float amount, string partName = "", string condomName = "")
    {
        string s = LocalizeDictionary.QueryThenParse(key);
        if (shooter != null) s = s.Replace("$shooter$", shooter.FirstName);
        if (partner != null) s = s.Replace("$target$", partner.FirstName);
        s = s.Replace("$amount$", amount.ToString("N0"));
        if (!string.IsNullOrEmpty(partName)) s = s.Replace("$part$", partName);
        if (!string.IsNullOrEmpty(condomName)) s = s.Replace("$condom$", condomName);
        return s;
    }
}
