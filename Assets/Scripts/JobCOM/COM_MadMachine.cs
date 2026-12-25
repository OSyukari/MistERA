using System;
using System.Collections.Generic;
using Newtonsoft.Json;

/// <summary>One event-only action on the affected body. The machine never borrows its host as an operator.</summary>
[Serializable]
public sealed class COM_MadMachine : COM_Sex
{
    public int action;
    public string toy = "";
    public string surfaceToy = "";
    public string channels = "";
    public string insertions = "";
    public float strength = 1;
    public float pain;
    public float hiddenLustGain;
    public bool grantBirthExperience = true;
    public string abnormalExpID = "";
    public string abnormalExpDesc = "";
    [JsonIgnore] public bool Masturbation => action == 13 || action == 14;
    [JsonIgnore] public bool Hypnotized => (comTags != null && comTags.Contains("hypnotised"))
        || (((action >= 13 && action <= 17) || action == 20) && (comTags == null || !comTags.Contains("eraduel")));

    // One gain per accepted action, independent of channel count. Card bodies
    // can be temporary copies. Practice resolves to its own isolated identity.
    internal void ApplyHiddenLust(Character_Trainable actor)
    {
        if (hiddenLustGain <= 0) return;
        var identity = actor.SocialIdentity;
        actor.Stats.ModStatusByExactID("chara_status_lust_hidden", hiddenLustGain);
        if (identity != null && identity != actor && identity.Stats != actor.Stats)
            identity.Stats.ModStatusByExactID("chara_status_lust_hidden", hiddenLustGain);
    }

    internal void ApplyAbnormalExperience(Character_Trainable actor)
    {
        if (string.IsNullOrEmpty(abnormalExpID) || actor == null) return;
        actor.AddAbnormalExperience(abnormalExpID, abnormalExpDesc);
        var identity = actor.SocialIdentity;
        if (identity != null && identity != actor)
            identity.AddAbnormalExperience(abnormalExpID, abnormalExpDesc);
    }

    internal static void ApplyAphrodisiac(StatsManager stats)
    {
        const string id = "chara_status_aphrodisiac";
        if ((stats.FindStatusByExactID(id)?.Severity ?? 0f) < 100f)
            stats.SetStatusSeverity(id, 100f);
    }

    // Invert BodyInternal's ellipsoid volume formula V = (C^2 / (4*pi)) * L * shapeFactor with L = aspectRatio * (C / pi).
    public static void DimensionsFromVolume(float volumeMl, out float circumference, out float length,
        float shapeFactor = 0.67f, float aspectRatio = 3.0f)
    {
        float v = Math.Max(1f, volumeMl);
        float denom = Math.Max(0.01f, shapeFactor * aspectRatio);
        circumference = (float)Math.Pow(4.0 * Math.PI * Math.PI * v / denom, 1.0 / 3.0);
        length = aspectRatio * circumference / (float)Math.PI;
    }

    internal static float LaserGain(StatsManager stats, string channel)
    {
        var status = stats.FindStatusByExactID(channel);
        var variants = (status?.BaseRef ?? scr_System_Serializer.current.GetByNameOrID_Status_Base(channel))?.variants;
        if (variants == null || variants.Count == 0 || stats.Climaxing?.Severity >= 1) return 0;
        float cap = variants[variants.Count - 1].threshold * (status?.VariantThresholdMod ?? 1f);
        return Math.Max(0, cap - (status?.Severity ?? 0f));
    }

    // Multiple organs can share one stimulation status. Pick one eligible
    // biological organ per channel, even on modified or duplicated anatomy.
    internal BodyInternal_Instance FindOrgan(Character_Trainable actor, char channel)
        => FindOrgan(actor, channel, insertions.IndexOf(channel) >= 0);

    internal static BodyInternal_Instance FindOrgan(Character_Trainable actor, char channel, bool insert)
    {
        var parts = actor.Body.Internals;
        for (int i = 0; i < parts.Count; i++)
        {
            var part = parts[i];
            if (part == null || part.IsArtificial) continue;
            var key = part.Base.sensitivityClassString;
            if (key == null || key.Length != 1 || key[0] != channel || !part.canBeStimulated) continue;
            if (insert && (!part.canBePenetrated || part.IsOccupiedByEquipment)) continue;
            return part;
        }
        return null;
    }

    public bool CanApply(Character_Trainable actor)
    {
        if (actor?.Body == null || actor.Stats == null) return false;
        // The mark itself can hurt even without a receptive V or W. Each
        // stimulation still requires a biological organ at execution time.
        if (action is 11 or 12 or 29) return true;
        if (toy.Length != 0)
        {
            var definition = scr_System_Serializer.current.GetByNameOrID_BodyInternal_Base(toy);
            if (definition?.isArtificial != true || insertions.Length != 0 && !definition.tags.Contains("penetration"))
                return false;
        }
        if (surfaceToy.Length != 0 && scr_System_Serializer.current.GetByNameOrID_BodyInternal_Base(surfaceToy)?.isArtificial != true)
            return false;
        if (action is 25 or 26)
            return FindOrgan(actor, 'V', true) != null;
        if (action is 4 or 5 or 6 or 17)
        {
            for (int i = 0; i < insertions.Length; i++)
                if (FindOrgan(actor, insertions[i]) == null) return false;
            return insertions.Length > 0;
        }
        for (int i = 0; i < channels.Length; i++)
            if (FindOrgan(actor, channels[i]) != null) return true;
        return false;
    }

    protected override bool ValidateCondition(List<string> tooltip, List<Character_Trainable> doers,
        List<Character_Trainable> receivers, COM com, out bool hardlock, COM_Variant variant = null,
        int actorCountMult = 1, I_IsJobGiver jobFaction = null, ActionPackage p = null)
    {
        hardlock = true;
        return doers?.Count == 1 && !(receivers?.Count > 0) && CanApply(doers[0])
            && base.ValidateCondition(tooltip, doers, receivers, com, out hardlock, variant, actorCountMult, jobFaction, p);
    }

    protected override bool ValidateCondition(List<string> tooltip, Character_Trainable doer, COM com,
        out bool hardlock, COM_Variant variant = null, I_IsJobGiver jobFaction = null, ActionPackage p = null)
    {
        hardlock = true;
        return CanApply(doer) && base.ValidateCondition(tooltip, doer, com, out hardlock, variant, jobFaction, p);
    }
}

/// <summary>Whole-body contact by a distinct duel actor, without an artificial tool.</summary>
[Serializable]
public sealed class COM_EraDuelPair : COM_Sex
{
    public string channels = "CVABM";
    public float strength = 2.5f;
    public float pain;
    public string abnormalExpID = "";
    public string abnormalExpDesc = "";

    internal void ApplyAbnormalExperience(Character_Trainable actor)
    {
        if (string.IsNullOrEmpty(abnormalExpID) || actor == null) return;
        actor.AddAbnormalExperience(abnormalExpID, abnormalExpDesc);
        var identity = actor.SocialIdentity;
        if (identity != null && identity != actor)
            identity.AddAbnormalExperience(abnormalExpID, abnormalExpDesc);
    }

    public static bool CanReceive(Character_Trainable actor, string channels = "CVABM")
    {
        if (actor?.Body == null || actor.Stats == null) return false;
        foreach (char channel in channels)
            if (COM_MadMachine.FindOrgan(actor, channel, false) != null) return true;
        return false;
    }

    protected override bool ValidateCondition(List<string> tooltip, List<Character_Trainable> doers,
        List<Character_Trainable> receivers, COM com, out bool hardlock, COM_Variant variant = null,
        int actorCountMult = 1, I_IsJobGiver jobFaction = null, ActionPackage p = null)
    {
        hardlock = true;
        return doers?.Count == 1 && receivers?.Count == 1 && doers[0] != null
            && CanReceive(receivers[0], channels) && doers[0].SocialIdentity != receivers[0].SocialIdentity
            && base.ValidateCondition(tooltip, doers, receivers, com, out hardlock, variant, actorCountMult, jobFaction, p);
    }
}

public partial class EvaluationPackage
{
    void ExecuteEraDuelPair(MessageCollect m, COM_EraDuelPair pair)
    {
        if (Receiver == null || Doer.SocialIdentity == Receiver.SocialIdentity) return;
        if (pair.comTags.Contains("forced") || ExtraCOMTags.Contains("forced")) hasPermission = false;
        stimulationBaseReceiverTags = new List<string>(ReceiverSelfTag);
        int pleasure = 0;
        float remainingPain = pair.pain;
        bool contacted = false;
        foreach (char channel in pair.channels)
        {
            var organ = COM_MadMachine.FindOrgan(Receiver, channel, false);
            if (organ == null) continue;
            var tags = OrganStimulationTags(true);
            float strength = pair.strength * GetCOMStrength(null, organ, pair, false);
            Stimulate(m, false, ref tags, pair, VariantID, ref pleasure, organ, Doer, strength, pain: remainingPain);
            MergeStimulationTags(true, tags);
            remainingPain = 0;
            contacted = true;
        }
        if (!contacted) return;
        // The recipient gains channel experience above. Credit the actor once per act.
        UtilityEX.CheckExperienceGainNoStimulate(Doer, 1, true, DoerSelfTag, ReceiverTargetTag, m.exp);
        if (DoerAttitude != Memory_Attitude.None) Doer.Memory.AddEntry(this);
        if (ReceiverAttitude != Memory_Attitude.None) Receiver.Memory.AddEntry(this);
        pair.ApplyAbnormalExperience(Receiver);
    }

    void ExecuteMadMachine(MessageCollect m, COM_MadMachine machine)
    {
        if (response < Memory_Response.Accept || !machine.CanApply(Doer)) return;
        if (machine.action == 12)
        {
            COM_MadMachine.ApplyAphrodisiac(Doer.Stats);
            return;
        }
        if (machine.action == 29)
        {
            // EROTIC_MOVE("スクワット"): non-sexual squat exercise (drains stamina/energy without organ stimulation).
            float cost = Math.Max(1f, machine.strength) * 5f;
            Doer.Stats.Stamina?.ModValue(-cost);
            Doer.Stats.Energy?.ModValue(-cost);
            Doer.Memory.AddEntry(this);
            return;
        }

        // Bypassing the permission check for a device is not a relationship grant.
        if (machine.comTags.Contains("forced") || ExtraCOMTags.Contains("forced")) hasPermission = false;

        // Artificial organs use the same definitions and geometry as handheld
        // toys, but have no inventory ID, wearer, or character to credit.
        BodyInternal_Instance tool = null;
        if (machine.toy.Length != 0)
        {
            tool = new BodyInternal_Instance();
            float sizeOverride = 0f, depthOverride = 0f;
            string customName = "";
            if (machine.action == 26)
            {
                var activeBaby = ReproductionUtility.FindOvum(Doer, OvumState.IntenseLabor);
                float babyVol = activeBaby?.foetusItem?.Comp_Ingestible != null
                    ? activeBaby.foetusItem.Comp_Ingestible.amount / 1.5f
                    : 0f;
                float birthVol = pSex != null && pSex.birthVolume > 0f
                    ? pSex.birthVolume
                    : (babyVol > 0f ? babyVol
                        : (scr_System_Serializer.current?.MasterList?.humanoid_Races?.CollectValidFoetus(Doer.Race?.ID, Doer.BaseID)?.size_end ?? 0f));
                customName = !string.IsNullOrEmpty(pSex?.birthObjectName)
                    ? pSex.birthObjectName
                    : (activeBaby?.foetusItem?.DisplayName ?? "");
                if (birthVol > 0f)
                {
                    var toyBase = scr_System_Serializer.current?.GetByNameOrID_BodyInternal_Base(machine.toy);
                    float shape = toyBase != null && toyBase.volumeShapeFactor > 0f ? toyBase.volumeShapeFactor : 0.67f;
                    COM_MadMachine.DimensionsFromVolume(birthVol, out sizeOverride, out depthOverride, shape);
                }
            }
            if (!tool.InitializeArtificial(machine.toy, -1, sizeOverride, depthOverride)) return;
            if (!string.IsNullOrEmpty(customName)) tool.customDisplayName = customName;
        }
        // In mixed actions the probe is a separate contact surface. The
        // shaft's penetration tags must never mark a surface-only contact.
        var surface = tool;
        if (machine.surfaceToy.Length != 0)
        {
            surface = new BodyInternal_Instance();
            if (!surface.InitializeArtificial(machine.surfaceToy, -1)) return;
        }

        ApplyMachineChannels(m, machine, tool, surface);
        machine.ApplyHiddenLust(Doer);
        machine.ApplyAbnormalExperience(Doer);
        // Delayed first-experience recording uses this action's end time.
        Doer.Memory.AddEntry(this);
        if (machine.action == 15 || machine.action == 16)
        {
            var tags = new List<string>(DoerSelfTag) { "stomach", "cum" };
            UtilityEX.CheckExperienceGainNoStimulate(Doer, 1, true, tags, ReceiverTargetTag, m.exp);
            if (machine.action == 16)
            {
                Doer.Stats.Stamina?.ModValue(1);
                Doer.Stats.Energy?.ModValue(1);
            }
        }
        if (machine.action == 25 || machine.action == 26)
        {
            // Mirror Labor_Contraction (nsfw_Labor_Events.json L122-124) without postpartum bed rest or Ovum creation.
            Doer.Stats.AddOrModStatus("chara_status_pain_birth", 2f);
            Doer.Stats.Stamina?.ModValue(-3f);
            Doer.Stats.Energy?.ModValue(-2f);
            if (machine.action == 26 && machine.grantBirthExperience)
            {
                // Mirror Womb.GiveBirthTo (Womb.cs L526): grant experience_birth once on pseudo-birth delivery.
                var birthTags = new List<string>(DoerSelfTag) { "birth" };
                UtilityEX.CheckExperienceGainNoStimulate(Doer, 1, true, birthTags, ReceiverTargetTag, m.exp);
            }
        }
    }

    void ApplyMachineChannels(MessageCollect m, COM_MadMachine machine, BodyInternal_Instance tool, BodyInternal_Instance surface)
    {
        stimulationBaseDoerTags = new List<string>(DoerSelfTag);
        stimulationBaseReceiverTags = new List<string>(ReceiverSelfTag);
        int pleasure = 0, toolPleasure = 0;
        // Charge pain once per AP. The normal pain status supplies the stress
        // modifiers, so a five-channel action doesn't apply five stress costs.
        float remainingPain = machine.pain;
        for (int i = 0; i < machine.channels.Length; i++)
        {
            char channel = machine.channels[i];
            var organ = machine.FindOrgan(Doer, channel);
            if (organ == null) continue;
            float strength = machine.strength * GetCOMStrength(tool, organ, machine, false);
            if (machine.insertions.IndexOf(channel) >= 0)
            {
                var history = new List<BodyInternal_Instance>(1) { organ };
                Penetrate(m, strength, false, ref history, ref toolPleasure, ref pleasure, tool, organ, extraPain: remainingPain);
            }
            else
            {
                var tags = OrganStimulationTags(false);
                Stimulate(m, true, ref tags, machine, VariantID, ref pleasure, organ,
                    machine.Masturbation ? Doer : null, strength, surface, remainingPain);
                MergeStimulationTags(false, tags);
            }
            remainingPain = 0;
        }
        if (machine.action == 11 && remainingPain > 0)
        {
            // Neither channel accepted the pulse. Keep the non-organ effects
            // without inventing stimulation, organ tags or a second pain cost.
            if (!extraDoerTags.Contains("has_pain")) extraDoerTags.Add("has_pain");
            var tags = new List<string>(DoerSelfTag) { "pain" };
            Doer.Stats.AddOrModStatus("chara_status_pain_sex", remainingPain);
            UtilityEX.CheckExperienceGainNoStimulate(Doer, remainingPain, true, tags, ReceiverTargetTag, m.exp);
        }
    }
}

/// <summary>
/// Composite sex COM that executes a sequence of real underlying COMs (e.g. V, A, and forced oral penetration)
/// in one event package so each penetration uses actual organ interactions, anatomy checks, and climax handling.
/// </summary>
[Serializable]
public sealed class COM_SexPackage : COM_Sex
{
    public List<string> subCommands = new List<string>();
    public int minRepeatPerSubCommand = 30;
    public bool requireDoerClimax = true;
    public bool clearClimaxDebuffBetweenSteps = true;

    public static void ClearPostClimaxDebuff(Character_Trainable actor)
    {
        var stats = actor?.Stats;
        if (stats == null) return;
        stats.Climaxing?.SeveritySet(0f);
        stats.FindStatusByExactID("chara_status_sexual_climax_after")?.SeveritySet(0f);
    }

    public bool HasAnyValidSubCommand(List<string> tooltip, List<Character_Trainable> doers,
        List<Character_Trainable> receivers, out bool hardlock, int actorCountMult = 1,
        I_IsJobGiver jobFaction = null, ActionPackage p = null)
    {
        hardlock = true;
        if (subCommands == null || subCommands.Count == 0) return false;
        var ser = scr_System_Serializer.current;
        if (ser == null) return false;
        for (int i = 0; i < subCommands.Count; i++)
        {
            var sub = ser.GetByNameOrID_COM(subCommands[i]);
            if (sub?.requirements?.requirement == null) continue;
            var tip = tooltip;
            if (sub.requirements.requirement.Validate(ref tip, doers, receivers, out bool subHardlock, null, actorCountMult, jobFaction, p))
            {
                hardlock = subHardlock;
                return true;
            }
            if (!subHardlock) hardlock = false;
        }
        return false;
    }

    protected override bool ValidateCondition(List<string> tooltip, List<Character_Trainable> doers,
        List<Character_Trainable> receivers, COM com, out bool hardlock, COM_Variant variant = null,
        int actorCountMult = 1, I_IsJobGiver jobFaction = null, ActionPackage p = null)
    {
        hardlock = true;
        return doers?.Count == 1 && receivers?.Count == 1
            && HasAnyValidSubCommand(tooltip, doers, receivers, out hardlock, actorCountMult, jobFaction, p)
            && base.ValidateCondition(tooltip, doers, receivers, com, out hardlock, variant, actorCountMult, jobFaction, p);
    }
}
