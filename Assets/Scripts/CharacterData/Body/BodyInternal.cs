using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System;
using Newtonsoft.Json;


public class BodyInternal_Base
{
    [JsonProperty] private string id = "";
    [JsonIgnore] public string ID { get { return id; } }


    [JsonProperty] private string tooltip = "";
    [JsonIgnore] public string Tooltip { get { return tooltip; } }


    [JsonProperty] private string displayName = "";
    [JsonIgnore] public string DisplayName { get { return LocalizeDictionary.QueryThenParse(displayName); } }

    public List<string> internalID = new List<string>();

    public List<BodyPartEquipSlot> AvailableSlots = new List<BodyPartEquipSlot>();
    public List<BodyEquipLayer> equipLayers = new List<BodyEquipLayer>();
    /// <summary> the parent part's slots whose coverage decides this organ's visibility (e.g. mouth -> Face). Empty = all parent slots </summary>
    public List<BodyPartEquipSlot> coverSlots = new List<BodyPartEquipSlot>();

    /// <summary> image prompt tags added while this organ is visible (see LLMUtils.CollectActorTags) </summary>
    public List<string> promptTags = new List<string>();
    /// <summary> optional destinations for visible promptTags and ordinary requested trait/skill tags; always tags stay flat </summary>
    public List<string> promptGroups = new List<string>();
    /// <summary> image prompt tags added regardless of visibility </summary>
    public List<string> promptTags_always = new List<string>();
    /// <summary> trait group ids (trait_Size_B, trait_Sensitivity_B...): the owner's current trait adds its promptTags_always always, promptTags while visible </summary>
    public List<string> requestTraits = new List<string>();
    /// <summary> skill ids (skill_expansion_V, skill_sensitivity_V...): the owner's current level adds its promptTags_always always, promptTags while visible </summary>
    public List<string> requestSkills = new List<string>();
    /// <summary> optional image prompt layer of every body that has this organ, after its part's (ActorPromptProfileUtility) </summary>
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public ActorPromptProfile promptProfile = null;

    public List<string> childID = new List<string>();

    public int sortOrder = 99;
    public List<string> tags = new List<string>();

    public string firstExperienceDesc = "";
    public List<string> virginityLossTags = new List<string>();

    public List<string> images_expansion = new List<string>();
    public List<string> images_volume = new List<string>();

    public List<string> GetAllChildsID()
    {
        List<string> value = new List<string>();
        foreach (string s in childID)
        {
            BodyPart_Base b = CharaOrigins.Instance.BodyPartIndex.GetPartByID(s);
            if (b != null) value.AddRange(b.GetAllChildsID());
        }

        value.AddRange(childID);
        return value;
    }

    /// <summary> In = the deeper organ (vagina -> womb, mouth -> stomach), Out = toward the outside; "ext" / a tag of an organ that holds nothing (clit) = the outside </summary>
    public string tag_directionIn = "";
    public string tag_directionOut = "";

    // hourly cum flow (Docs/Body/Plan_InternalFluidFlow.md), 0 = off
    /// <summary> seep in: the In organ is kept at this share of the cum held here </summary>
    public float seepTargetRatio = 0;
    /// <summary> seep in: at most this share of the cum held here moves in per hour </summary>
    public float seepMaxStep = 0;
    /// <summary> flow back: holding more cum than the Out organ, this share of the difference flows out per hour </summary>
    public float backflowShare = 0;
    /// <summary> overflow: this share of the cum above VolumeCapacity flows into the Out organ per hour (never to the outside) </summary>
    public float overflowShare = 0;
    /// <summary> a load pushed out of the body past max capacity: this share lands as the liquid's leak trace, the rest on the floor </summary>
    public float leakTraceRatio = 0;

    [JsonIgnore] public bool canOverflowIn { get { return tag_directionIn != ""; } }
    [JsonIgnore] public bool canOverflowOut { get { return tag_directionOut != ""; } }

    public string memory_ingest_liquid = "";
    public string memory_ingest_solid = "";

    /// <summary>
    /// slots body traces can sit on this organ (breast: Nipples), empty = traces landing here go to the parent part, on its
    /// slot from coverSlots (mouth -> Face) (Docs/Body/Plan_BodyTraces.md)
    /// </summary>
    public List<BodyPartEquipSlot> traceSlots = new List<BodyPartEquipSlot>();
    /// <summary> leaves traces on what it touches (mouth: saliva, teeth marks); false = uses the parent part's list </summary>
    public bool canLeaveTraces = false;
    /// <summary> trace definition ids this organ can leave </summary>
    public List<string> leaveTraceIDs = new List<string>();
    /// <summary> penis: part of a load caught by a worn condom that stays on the penis as a cum trace </summary>
    public float wornContainerCumTraceRatio = 0;
    /// <summary> container organ (vagina, anus): part of a load shot into it that stays on the penetrating penis as a cum trace </summary>
    public float penetratorCumTraceRatio = 0;

    public string sensitivityClassString = "";
    public string traitClassString = "";
    public string maxSensitivityStatString = "";

    /// <summary> kojo reaction tag added when the organ becomes exposed (Character_Trainable memory diff); its dictionary text is the short exposed label </summary>
    public string exposedKojoID = "";
    /// <summary> BodyDescriptionProfile id of this organ's description line (Docs/Body/Plan_CharacterDescription.md), empty = none </summary>
    public string descriptionProfile = "";
    /// <summary> optional portrait-only self key (naked_penis), added while the organ's cover slots carry no coverage at all - see-through counts as covered (Character_Body.ExposedPortraitKeys) </summary>
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public string exposedKeyword = null;
    public string deflateEventID = "";

    public bool needLubrication = false;

    public string lubricationStatID = "";
    // Bonus is in lubrication points; the half-bonus liquid amount is in ml.
    public float liquidLubricationBonusMax = 0;
    public float liquidLubricationHalfAmountMl = 0;

    // Sex DC modifier while this organ is penetrated (needLubrication only), in signed D20 points:
    // trunc(clamp(EffectiveLubrication * scale + offset, min, max)).
    public float lubricationDCScale = 0;
    public float lubricationDCOffset = 0;
    public int lubricationDCMin = 0;
    public int lubricationDCMax = 0;
    // Failed sex DC while this organ is penetrated: the penetrator's pleasure multiplier (never blocks climax),
    // and extra pain (multiple of the act strength) when the penetrated side is the doer.
    public float failedDCPenetratorPleasureMult = 0.5f;
    public float failedDCPenetratedDoerPainMult = 0.5f;
    // Failed sex DC: Fear/Badwill a penetrated receiver gains toward the penetrator.
    public int failedDCRelationshipDecline = 1;

    public float sizeRatio = 0, stretch_ratio = 1, aroused_stretchMod = 0;

    public float depthRatio = 0, aroused_depthMod = 1;

    public float volumeRatio = 0, visibleExpansionRatio = 1, maxExpansionRatio = 1;

    /// <summary>True for item-backed artificial organs (strap-on, dildo, onahole): usable in sex acts without altering biological gender/body checks.</summary>
    public bool isArtificial = false;
    /// <summary>Optional fixed dimensions (> 0 overrides height/weight ratio scaling when initializing an artificial or fixed-size organ).</summary>
    public float fixedSize = 0f, fixedDepth = 0f, fixedVolume = 0f;
    /// <summary>Shape multiplier for physical volume approximation: (C^2 / (4*pi)) * L * volumeShapeFactor (0.85 tapered, 1.0 cylinder, 0.67 ellipsoid).</summary>
    public float volumeShapeFactor = 0.85f;
    /// <summary>Optional fixed physical volume in ml (> 0 overrides the geometric approximation, e.g. 350 ml beer can).</summary>
    public float fixedPhysicalVolume = 0f;
    /// <summary>Multiplier for extra pain when (CurrentlyContained + inserted volume) exceeds EffectiveExpansionVolume during penetration.</summary>
    public float volumePainScale = 1.5f;
}

