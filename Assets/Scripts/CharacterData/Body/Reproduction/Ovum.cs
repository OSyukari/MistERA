using Newtonsoft.Json;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using System;
using UnityEngine.UIElements;
using Cysharp.Threading.Tasks;


public class Ovum
{
    public float ovumPower = 0;
    public float fertility = 0;

    // ── Filled by the womb on creation ────────────────────────────────────
    public int lifespan, totalLifespan;              // viability window in in-game minutes

    public float fertilizationChance;  // per 1ml of cum, checked once per hour

    public Ovum() { }

    public Ovum(BodyInternal_Womb womb, Character_Trainable owner, ReproductionTemplate template)
    {
        // TODO more codes on ovum

        /*
        Fertilization procedure:
        1. check owner allow fert from all, or if fertilization floor.
        2. check target, if target can fertilize all, or if fertilization floor
        3. if both not same race, fert / 2
        4. if not sharing a same tag, fert / 2
        5. floor value

        Determining gender and race? random from parent race. check if they restrict gender though
         */
        this.womb = womb;

        lifespan = template.ovumLifespanMinutes;
        totalLifespan = template.ovumLifespanMinutes;
        fertilizationChance = template.fertilizationChance;
        Owner = owner;
        motherNameFallback = owner == null ? "" : owner.FirstName;
    }

    [JsonIgnore]
    public Character_Trainable Owner
    {
        get
        {
            if (_owner == null && ownerRef != -1)
            {
                _owner = scr_System_CampaignManager.current.FindInstanceByID(ownerRef);
            }
            return _owner;
        }
        set
        {
            _owner = value;
            ownerRef = value == null ? -1 : value.RefID;
        }
    }
    Character_Trainable _owner = null;
    [JsonProperty]
    protected int ownerRef = -1;

    // Snapshot of the mother's FirstName taken at conception. Ovum/managedChilds can outlive the
    // mother (e.g. she's deleted from the world while a birthed-but-unmanaged child is still
    // tracked), at which point Owner resolves to null and this is the only remaining name to show -
    // same reasoning as fatherName below, mirrored for the mother's side.
    [JsonProperty] protected string motherNameFallback = "";
    [JsonIgnore] public string MotherName { get { return Owner != null ? Owner.FirstName : motherNameFallback; } }

    // Legacy reference from before fatherName/fatherRaceID existed. Kept only so old saves can
    // still recover their father data on load; MigrateLegacyFatherData() copies it out into the
    // strings below and clears this. Nothing should rely on this being set for new pregnancies —
    // the cum item it points to is disposable and may get cleaned up from the world over time.
    public Item_Instance_Cum father = null;

    // Copied out of the fertilizing Item_Instance_Cum at Fertilize() time (or migrated from the
    // legacy `father` reference above). The cum item itself is not kept referenced here: it is a
    // disposable world item that eventually gets cleaned up, while the ovum/foetus may need this
    // data for the rest of the pregnancy.
    [JsonProperty("fatherName")] string _fatherName = "";
    [JsonIgnore]
    public string fatherName
    {
        get { MigrateLegacyFatherData(); return _fatherName; }
        set { _fatherName = value; }
    }

    [JsonProperty("fatherRaceID")] string _fatherRaceID = "";
    [JsonIgnore]
    public string fatherRaceID
    {
        get { MigrateLegacyFatherData(); return _fatherRaceID; }
        set { _fatherRaceID = value; }
    }

    // which side's race the foetus was rolled to take after (true = father, false = mother).
    public bool useFatherRace = false;

    /// <summary>
    /// Old saves (from before fatherName/fatherRaceID existed) only have the legacy `father`
    /// cum reference. Pull the needed data out of it once, then drop the reference so it doesn't
    /// linger for the rest of the pregnancy.
    /// </summary>
    void MigrateLegacyFatherData()
    {
        if (_fatherRaceID == "" && father != null)
        {
            _fatherName = father.FatherName;
            _fatherRaceID = father.raceID;
            father = null;
        }
    }

    [JsonIgnore]
    public string FoetusRaceID
    {
        get { return useFatherRace ? fatherRaceID : (Owner == null ? "" : Owner.Race.ID); }
    }

    public void Fertilize(Item_Instance_Cum fertilizer)
    {
        if (State != OvumState.Default) return;
        var masterlist = scr_System_Serializer.current.MasterList.humanoid_Races;

        var fatherf = masterlist.CollectValidFoetus(fertilizer.raceID, fertilizer.baseID);
        var fatherops = new List<string>();
        var motherf = masterlist.CollectValidFoetus(Owner.Race.ID, Owner.BaseID);
        var motherops = new List<string>();

        if (fatherf != null)
        {
            fatherops.AddRange(fatherf.offspring_templates);
            if (fertilizer.templateID != "" && !fatherops.Contains(fertilizer.templateID))
            {
                var template = scr_System_Serializer.current.MasterList.Character_Bases.GetGeneratorByID(fertilizer.templateID);
                if (template != null && template.allowDuplicateID) fatherops.Add(fertilizer.templateID);
            }
        }

        if (motherf != null)
        {
            motherops.AddRange(motherf.offspring_templates);
            if (Owner.baseTemplateID != "" && !motherops.Contains(Owner.baseTemplateID))
            {
                var template = scr_System_Serializer.current.MasterList.Character_Bases.GetGeneratorByID(Owner.baseTemplateID);
                if (template != null && template.allowDuplicateID) motherops.Add(Owner.baseTemplateID);
            }
        }

        bool fatherEligible = fatherops.Count > 0;
        bool motherEligible = motherops.Count > 0;
        if (!fatherEligible && !motherEligible)
        {
            Debug.LogError($"error fertilization failed, father {fatherf != null} {fatherops.Count} mother {motherf != null} {motherops.Count}");
            return;
        }
        foetus = new FoetusTemplates();

        // store father data now: the cum item is disposable and may be cleaned up from the
        // world later in the pregnancy, so nothing here should keep a live reference to it.
        fatherName = fertilizer.FatherName;
        fatherRaceID = fertilizer.raceID;

        // first roll: which parent's race the foetus takes after. 50/50 if both sides have at
        // least one valid offspring template, otherwise whichever side has options.
        useFatherRace = fatherEligible && motherEligible ? Utility.Dice(1, 2) == 1 : fatherEligible;
        var chosenSource = useFatherRace ? fatherf : motherf;
        var chosenOps = useFatherRace ? fatherops : motherops;

        foetus.MergeWith(chosenSource);

        // second roll: which specific template (e.g. male/female variant) within that side.
        foetus.offspring_templates = new List<string>() { Utility.GetRandomElement(chosenOps) };

        State = OvumState.Fertilized;
        this.lifespan = 0;
    }

    [JsonIgnore]
    public string Tooltip
    {
        get
        {
            var header = LocalizeDictionary.QueryThenParse("ovum_itemTooltip")
                .Replace("$race$", LocalizeDictionary.QueryThenParse(FoetusRaceID))
                .Replace("$mother$", MotherName)
                .Replace("$motherRace$", Owner == null ? "" : LocalizeDictionary.QueryThenParse(Owner.Race.ID))
                .Replace("$father$", fatherName)
                .Replace("$fatherRace$", LocalizeDictionary.QueryThenParse(fatherRaceID));
            return $"{header}\nstate {this.State}\nlifespan {lifespan}\nsize {(foetusItem == null ? "0" : $"{foetusItem.Comp_Ingestible.amount}")}\nmaxsize {(foetus == null ? "0" : $"{foetus.size_end}")}";
        }
    }

    public string GetImage(bool hasMultiplet)
    {
        if (State == OvumState.Fertilized)
        {
            var ratio = lifespan / foetus.duration_fertilized;
            var index = Math.Clamp(ratio * ReproductionUtility.fertilizedStages.Length, 0, ReproductionUtility.fertilizedStages.Length - 1);
            return ReproductionUtility.fertilizedStages[index];
        }
        if (State == OvumState.Implanted)
        {
            return ReproductionUtility.egg_implanted;
        }
        if (State > OvumState.Implanted)
        {
            float ratio = (float)lifespan / (float)(foetus.duration_first + foetus.duration_second + foetus.duration_third);

            if (hasMultiplet && foetus.images_multiplet?.Count > 0)
            {
                var index = (int)Math.Clamp(ratio * foetus.images_multiplet.Count, 0, foetus.images_multiplet.Count - 1);
                return foetus.images_multiplet[index];
            }
            else if (foetus.images.Count > 0)
            {
                var index = (int)Math.Clamp(ratio * foetus.images.Count, 0, foetus.images.Count - 1);
                return foetus.images[index];
            }
        }
        return "";
    }

    [JsonProperty] public FoetusTemplates foetus = null;

    public void HourTick(BodyInternal_Womb wb)
    {
        if (State == OvumState.Default)
        {
            lifespan -= 60;
            if (lifespan <= 0) State = OvumState.Aborted;
            return;
        }
        // advance ovum stage
        if (State == OvumState.Fertilized)
        {
            if (foetus == null) State = OvumState.Aborted;
            else
            {
                foetus.Advance(this);
            }
        }
        else if (State == OvumState.Final_RequireHelp || State == OvumState.IntenseLabor)
        {
            // waits for a C-section / progress is measured by clock (intenseStartTime)
        }
        else if (State == OvumState.Final)
        {
            // foetus no longer advance
            // early labor pauses while the mother is dormant (parked fallback worker) - resumes once she wakes
            var mother = wb?.source?.Owner;
            if (mother == null || !mother.IsDormant) lifespan += 60; // was reset to 0 when state change
        }
        else if (State > OvumState.Fertilized)
        {
            if (foetus == null) State = OvumState.Aborted;
            else if (foetusItem == null || !wb.source.HasContent(foetusItem))
            {
                State = OvumState.Aborted;
            }
            else
            {
                foetus.Advance(this);
            }

        }

    }

    string _ovumname = null;
    [JsonIgnore]
    public string OvumName
    { get
        {
            if (_ovumname == null)
            {
                _ovumname = LocalizeDictionary.QueryThenParse("ovum_finalName")
                    .Replace("$mother$", MotherName)
                    .Replace("$father$", fatherName);
            }
            return _ovumname;
        } }


    [JsonProperty] protected int foetusItemRef = -1;
    Item_Instance _foetusItem = null;
    [JsonIgnore]
    public Item_Instance foetusItem
    {
        get
        {
            if (_foetusItem == null && foetusItemRef != -1)
            {
                _foetusItem = scr_System_CampaignManager.current.FindItemInstanceByID(foetusItemRef);
            }
            return _foetusItem;
        }
        set
        {
            _foetusItem = value;
            foetusItemRef = value == null ? -1 : value.RefID;
        }
    }
    /// <summary>
    /// Progress (0-1) through the current OvumState only, mirroring the same phase-boundary math
    /// FoetusTemplates.Advance() already uses for its size lerp. Returns 0 for states with no
    /// well-defined single-phase length (Default/Aborted/Fertilized/Final/Final_RequireHelp).
    /// </summary>
    public float CurrentPhaseProgress()
    {
        if (foetus == null) return 0f;

        float t;
        switch (State)
        {
            case OvumState.Implanted:
                t = (float)lifespan / foetus.duration_implanted;
                break;
            case OvumState.First_trimester:
                t = (float)(lifespan - foetus.duration_implanted) / (foetus.duration_first - foetus.duration_implanted);
                break;
            case OvumState.Second_trimester:
                t = (float)(lifespan - foetus.duration_first) / foetus.duration_second;
                break;
            case OvumState.Third_trimester:
                t = (float)(lifespan - foetus.duration_first - foetus.duration_second) / foetus.duration_third;
                break;
            default:
                return 0f;
        }
        return Math.Max(0f, Math.Min(1f, t));
    }

    public bool isOlderThan(Ovum ov)
    {
        if (ov == null) return true;
        if (this.State != ov.State) return this.State > ov.State;
        return this.lifespan > ov.lifespan;
    }

    public OvumState State = OvumState.Default;

    /// <summary>IntenseLabor only: when this baby's intense stage started, and how long it lasts (minutes).</summary>
    public DateTime intenseStartTime;
    public int intenseDuration = 0;
    /// <summary>IntenseLabor only: time of the previous birth roll (ReproductionUtility.RollLaborBirth).</summary>
    public DateTime lastBirthRollTime;

    /// <summary>
    /// IntenseLabor only: elapsed share of intenseDuration, by clock (keeps advancing while the mother is not resting).
    /// Not clamped - above 1 once the stage has run its length.
    /// </summary>
    [JsonIgnore] public float IntenseProgress
    {
        get
        {
            if (State != OvumState.IntenseLabor) return 0f;
            if (intenseDuration <= 0) return 1f;
            return (float)(scr_System_Time.current.getCurrentTime() - intenseStartTime).TotalMinutes / intenseDuration;
        }
    }

    [JsonIgnore] public bool isEarlyLaborOver { get { return State == OvumState.Final && lifespan >= totalLifespan; } }
    [JsonIgnore]
    public int FertilizedStage
    {
        get
        {
            if (State != OvumState.Fertilized) return -1;
            return 0;
        }
    }
    [JsonIgnore]
    public int ReleaseStage
    {
        get
        {
            if (State != OvumState.Default) return -1;
            var diff = totalLifespan - lifespan;
            if (diff > 240) return -1;
            else if (diff >= 120) return 1;
            return 0;
        }
    }

    [JsonIgnore] public BodyInternal_Womb womb; // injected
}

public enum OvumState
{
    Default,
    Aborted,
    Fertilized,
    // created item in womb
    Implanted,
    // 1st to 3rd trimester are here to distinguish phase and apply different debuff
    First_trimester,
    Second_trimester,
    Third_trimester,
    // early labor (lifespan counts minutes up to totalLifespan)
    Final,
    // unsafe delivery found when early labor ended - waits for a C-section (whole labor)
    Final_RequireHelp,
    // this baby is being born: Labor_Contraction events roll the birth (appended - OvumState is saved as int)
    IntenseLabor
}