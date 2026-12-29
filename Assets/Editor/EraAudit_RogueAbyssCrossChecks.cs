using System;
using System.Collections.Generic;
using System.Linq;
using MistEra.Duels.Ocg;
using NUnit.Framework;

/// <summary>
/// End-to-end EditMode audit tests for EraRogue (61 events), EraAbyssActor (7 events),
/// and EraCrossSupport (11 events) — 79 events total:
/// 1) Real EventInstance + COM execution via EraDuelEventAuditHarness.RunDuelEvent(...)
///    covering all 79 events across gender/branch/fan-out/fallback paths and eligibility gates.
/// 2) Live OcgDuel Lua scenarios via EraDuelEventAuditHarness.RunLuaScenario(...)
///    verifying Stage.Notify("duel:&lt;id&gt;:&lt;trigger&gt;", ...) emission and COM polarity.
/// </summary>
public class EraAudit_RogueAbyssCrossChecks
{
    [TearDown]
    public void TearDown()
    {
        EraDuelEventAuditHarness.CleanupActors();
    }

    static Dictionary<string, List<Character_Trainable>> MakeScopes(
        Character_Trainable owner,
        Character_Trainable opponent,
        Character_Trainable source = null,
        params Character_Trainable[] targets)
    {
        var scopes = new Dictionary<string, List<Character_Trainable>>
        {
            ["duelOwner"] = owner != null ? new List<Character_Trainable> { owner } : new List<Character_Trainable>(),
            ["duelOpponent"] = opponent != null ? new List<Character_Trainable> { opponent } : new List<Character_Trainable>(),
            ["duelSource"] = source != null ? new List<Character_Trainable> { source } : new List<Character_Trainable>(),
            ["duelTargets"] = targets != null ? targets.Where(t => t != null).ToList() : new List<Character_Trainable>(),
            ["duelFieldFemales"] = new List<Character_Trainable>(),
            ["duelFieldMales"] = new List<Character_Trainable>(),
        };
        var all = new List<Character_Trainable>();
        foreach (var kv in scopes)
            foreach (var c in kv.Value)
                if (!all.Contains(c)) all.Add(c);
        scopes["duelAll"] = all;
        return scopes;
    }

    static Dictionary<string, List<string>> Append(params (string key, string value)[] pairs)
    {
        var d = new Dictionary<string, List<string>>();
        foreach (var (k, v) in pairs)
            d[k] = new List<string> { v };
        return d;
    }

    static string WrapLua(string bodyLua, string postReloadLua = null)
    {
        var sb = new System.Text.StringBuilder("EraGenderTable={");
        int[] females = {
            38033121, 39873, 39874, 59830, 59831, 59560, 159560
        };
        foreach (int id in females) sb.Append('[').Append(id).Append("]=1,");
        sb.Append("[46986414]=2,}\nEraCharacterTable={");
        foreach (int id in OcgLibrary.AllCharacterCardIds()) sb.Append('[').Append(id).Append("]=true,");
        sb.Append("}\nDebug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)\n");
        sb.Append("Debug.SetPlayerInfo(0,8000,0,0)\n");
        sb.Append("Debug.SetPlayerInfo(1,8000,0,0)\n");
        sb.Append(bodyLua);
        sb.Append("\nDebug.ReloadFieldEnd()\n");
        if (!string.IsNullOrEmpty(postReloadLua)) sb.Append(postReloadLua).Append('\n');
        sb.Append("if Era and Era.InstallMaterialEvents then Era.InstallMaterialEvents() end\n");
        return sb.ToString();
    }

    // =========================================================================
    // PART 1: EraRogue — All 61 Events
    // =========================================================================

    [Test]
    public void Rogue_NarrationSoloStrideAndChain_All14Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("RogueOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("RogueOpp", isMale: false);
        var host = EraDuelEventAuditHarness.CreateActor("RogueHost", isMale: false);
        var partner = EraDuelEventAuditHarness.CreateActor("RoguePartner", isMale: false);

        // 4 converted events
        foreach (int cardId in new[] { 59865, 59869, 79875, 99720 })
        {
            var r = EraDuelEventAuditHarness.RunDuelEvent(cardId, "converted", host, MakeScopes(owner, opp, null, host));
            r.AssertSucceeded($"EraDuel_{cardId}_converted");
        }

        // 5 unit action narration events
        foreach (var (cardId, trig) in new[]
        {
            (59866, "search"), (59866, "suppress"), (59867, "destroy"),
            (59868, "recover"), (59868, "negate")
        })
        {
            var r = EraDuelEventAuditHarness.RunDuelEvent(cardId, trig, host, MakeScopes(owner, opp, null, host));
            r.AssertSucceeded($"EraDuel_{cardId}_{trig}");
        }

        // 3 recovery/edict narration events
        foreach (var (cardId, trig) in new[]
        {
            (79875, "relics"), (99721, "master"), (99721, "unit")
        })
        {
            var r = EraDuelEventAuditHarness.RunDuelEvent(cardId, trig, host, MakeScopes(owner, opp, null, host),
                Append(("duelCounters", "150")));
            r.AssertSucceeded($"EraDuel_{cardId}_{trig}");
        }

        // 59869_stride: all 4 fan-out flags (0=single, 1=first, 2=middle, 3=last)
        foreach (string flag in new[] { "0", "1", "2", "3" })
        {
            var r = EraDuelEventAuditHarness.RunDuelEvent(59869, "stride", host, MakeScopes(owner, opp, null, host),
                Append(("duelCounters", flag)));
            r.AssertSucceeded($"EraDuel_59869_stride(flag={flag})");
        }

        // 79875_chain: paired caress (duelSource=partner -> duelTargets=host)
        var rChain = EraDuelEventAuditHarness.RunDuelEvent(79875, "chain", host, MakeScopes(owner, opp, partner, host));
        rChain.AssertSucceeded("EraDuel_79875_chain");
    }

    [Test]
    public void Rogue_Capture_PenetrateAndCaress_All4Events_Succeed()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("MaleOwner", isMale: true);
        var femOwner = EraDuelEventAuditHarness.CreateActor("FemOwner", isMale: false);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var host = EraDuelEventAuditHarness.CreateActor("Host", isMale: false);

        foreach (int cardId in new[] { 59865, 99720 })
        {
            // Male owner -> penetrate (com_sex_P_missionary_force with ignoreRequireExisting:true)
            var rPen = EraDuelEventAuditHarness.RunDuelEvent(cardId, "capture", host, MakeScopes(maleOwner, opp, null, host));
            rPen.AssertSucceeded($"EraDuel_{cardId}_capture_penetrate");

            // Female owner -> caress (com_sex_eraduel_paired_caress)
            var rCar = EraDuelEventAuditHarness.RunDuelEvent(cardId, "capture", host, MakeScopes(femOwner, opp, null, host));
            rCar.AssertSucceeded($"EraDuel_{cardId}_capture_caress");
        }
    }

    [Test]
    public void Rogue_Lock_All25Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("LockOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("LockOpp", isMale: false);
        var host = EraDuelEventAuditHarness.CreateActor("LockHost", isMale: false);

        // RogueAction("lock") samples uniformly from { milk, mark, insert, shock, beam }.
        // Deterministic seed + 25 runs per card exercises all 5 variants on each of the 5 cards (25 events).
        UnityEngine.Random.InitState(59866);
        foreach (int cardId in new[] { 59866, 59867, 59868, 99720, 99721 })
        {
            for (int i = 0; i < 25; i++)
            {
                var r = EraDuelEventAuditHarness.RunDuelEvent(cardId, "lock", host, MakeScopes(owner, opp, null, host));
                r.AssertSucceeded($"EraDuel_{cardId}_lock(iter={i})");
            }
        }
    }

    [Test]
    public void Rogue_Feast_All8Events_MaleAndFemaleOwner_Succeed()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("FeastMale", isMale: true);
        var femOwner = EraDuelEventAuditHarness.CreateActor("FeastFem", isMale: false);
        var opp = EraDuelEventAuditHarness.CreateActor("FeastOpp", isMale: false);
        var host = EraDuelEventAuditHarness.CreateActor("FeastHost", isMale: false);

        // batch = (master ? 0x10000 : 0) + total*256 + remaining
        string batchFirst = (0x10000 + 2 * 256 + 2).ToString();
        string batchLast = (0x10000 + 2 * 256 + 1).ToString();

        UnityEngine.Random.InitState(79875);
        // Male owner covers: self, paired, tendril, caress, kiss, oral, breast
        for (int i = 0; i < 25; i++)
        {
            var r1 = EraDuelEventAuditHarness.RunDuelEvent(79875, "feast", host, MakeScopes(maleOwner, opp, null, host),
                Append(("duelCounters", batchFirst)));
            r1.AssertSucceeded($"EraDuel_79875_feast_male_first(iter={i})");

            var r2 = EraDuelEventAuditHarness.RunDuelEvent(79875, "feast", host, MakeScopes(maleOwner, opp, null, host),
                Append(("duelCounters", batchLast)));
            r2.AssertSucceeded($"EraDuel_79875_feast_male_last(iter={i})");
        }

        // Female owner covers: lick (com_sex_oral_V) as well as kiss/self/paired/tendril/caress
        for (int i = 0; i < 15; i++)
        {
            var r1 = EraDuelEventAuditHarness.RunDuelEvent(79875, "feast", host, MakeScopes(femOwner, opp, null, host),
                Append(("duelCounters", batchFirst)));
            r1.AssertSucceeded($"EraDuel_79875_feast_fem_first(iter={i})");

            var r2 = EraDuelEventAuditHarness.RunDuelEvent(79875, "feast", host, MakeScopes(femOwner, opp, null, host),
                Append(("duelCounters", batchLast)));
            r2.AssertSucceeded($"EraDuel_79875_feast_fem_last(iter={i})");
        }
    }

    [Test]
    public void Rogue_EdictMasterAndUnit_All10Events_MaleAndFemaleOwner_Succeed()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("EdictMale", isMale: true);
        var femOwner = EraDuelEventAuditHarness.CreateActor("EdictFem", isMale: false);
        var opp = EraDuelEventAuditHarness.CreateActor("EdictOpp", isMale: false);
        var host = EraDuelEventAuditHarness.CreateActor("EdictHost", isMale: false);

        UnityEngine.Random.InitState(99721);
        // edict_master: Male -> { milk, kiss, oral, breast }; Female -> { milk, kiss, lick }
        for (int i = 0; i < 20; i++)
        {
            EraDuelEventAuditHarness.RunDuelEvent(99721, "edict_master", host, MakeScopes(maleOwner, opp, null, host))
                .AssertSucceeded($"EraDuel_99721_edict_master_male(iter={i})");
        }
        for (int i = 0; i < 15; i++)
        {
            EraDuelEventAuditHarness.RunDuelEvent(99721, "edict_master", host, MakeScopes(femOwner, opp, null, host))
                .AssertSucceeded($"EraDuel_99721_edict_master_fem(iter={i})");
        }

        // edict_unit: Male -> { beam, kiss, oral, ride }; Female -> { beam, kiss, lick }
        for (int i = 0; i < 20; i++)
        {
            EraDuelEventAuditHarness.RunDuelEvent(99721, "edict_unit", host, MakeScopes(maleOwner, opp, null, host))
                .AssertSucceeded($"EraDuel_99721_edict_unit_male(iter={i})");
        }
        for (int i = 0; i < 15; i++)
        {
            EraDuelEventAuditHarness.RunDuelEvent(99721, "edict_unit", host, MakeScopes(femOwner, opp, null, host))
                .AssertSucceeded($"EraDuel_99721_edict_unit_fem(iter={i})");
        }
    }

    [Test]
    public void Rogue_EligibilityGates_RejectTemporaryOnlyActors()
    {
        var tempOwner = EraDuelEventAuditHarness.CreateActor("TempOwner", isMale: true, temporary: true);
        var tempOpp = EraDuelEventAuditHarness.CreateActor("TempOpp", isMale: false, temporary: true);
        var tempHost = EraDuelEventAuditHarness.CreateActor("TempHost", isMale: false, temporary: true);
        var tempPartner = EraDuelEventAuditHarness.CreateActor("TempPartner", isMale: false, temporary: true);

        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(59865, "converted", tempHost, MakeScopes(tempOwner, tempOpp, null, tempHost)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(59865, "capture", tempHost, MakeScopes(tempOwner, tempOpp, null, tempHost)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(79875, "chain", tempHost, MakeScopes(tempOwner, tempOpp, tempPartner, tempHost)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(59866, "lock", tempHost, MakeScopes(tempOwner, tempOpp, null, tempHost)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(99721, "edict_master", tempHost, MakeScopes(tempOwner, tempOpp, null, tempHost)).Started);
    }

    // =========================================================================
    // PART 2: EraAbyssActor — All 7 Events
    // =========================================================================

    [Test]
    public void AbyssActor_79806_79807_AuditionAndPinch_MaleAndFemaleOwner_Succeed()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("DirectorMale", isMale: true);
        var femOwner = EraDuelEventAuditHarness.CreateActor("DirectorFem", isMale: false);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var actress = EraDuelEventAuditHarness.CreateActor("Actress", isMale: false);

        foreach (var (cardId, trig) in new[]
        {
            (79806, "audition"), (79806, "audition_destroy"),
            (79807, "pinch"), (79807, "pinch_destroy")
        })
        {
            // Male owner -> com_sex_eraduel_expose + com_sex_P_missionary
            EraDuelEventAuditHarness.RunDuelEvent(cardId, trig, actress, MakeScopes(maleOwner, opp, null, actress))
                .AssertSucceeded($"EraDuel_{cardId}_{trig}_male");

            // Female owner -> com_sex_eraduel_expose + solo fallback com_sex_eraduel_vaginal_assault
            EraDuelEventAuditHarness.RunDuelEvent(cardId, trig, actress, MakeScopes(femOwner, opp, null, actress))
                .AssertSucceeded($"EraDuel_{cardId}_{trig}_fem");
        }
    }

    [Test]
    public void AbyssActor_79808_Harem_All5Branches_MultiAndFemaleOwner_Succeed()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("HaremMale", isMale: true);
        var femOwner = EraDuelEventAuditHarness.CreateActor("HaremFem", isMale: false);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var a1 = EraDuelEventAuditHarness.CreateActor("Actress1", isMale: false);
        var a2 = EraDuelEventAuditHarness.CreateActor("Actress2", isMale: false);

        // All 5 branches with Male owner
        foreach (string branch in new[] { "0", "1", "2", "3", "4" })
        {
            EraDuelEventAuditHarness.RunDuelEvent(79808, "harem", a1, MakeScopes(maleOwner, opp, null, a1),
                Append(("aaHaremBranch", branch)))
                .AssertSucceeded($"EraDuel_79808_harem_male(branch={branch})");
        }

        // Multi-target sharedGroupOpening (skipOpening=1 on second actress)
        EraDuelEventAuditHarness.RunDuelEvent(79808, "harem", a1, MakeScopes(maleOwner, opp, null, a1, a2),
            Append(("aaHaremBranch", "2")))
            .AssertSucceeded("EraDuel_79808_harem_multi");

        // Female owner solo fallbacks for branches 0..4
        foreach (string branch in new[] { "0", "1", "2", "3", "4" })
        {
            EraDuelEventAuditHarness.RunDuelEvent(79808, "harem", a1, MakeScopes(femOwner, opp, null, a1),
                Append(("aaHaremBranch", branch)))
                .AssertSucceeded($"EraDuel_79808_harem_fem(branch={branch})");
        }
    }

    [Test]
    public void AbyssActor_79808_HaremDestroy_All4Branches_Succeed()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("Director3P", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var a1 = EraDuelEventAuditHarness.CreateActor("ActressA", isMale: false);
        var a2 = EraDuelEventAuditHarness.CreateActor("ActressB", isMale: false);

        foreach (string branch in new[] { "0", "1", "2", "3" })
        {
            EraDuelEventAuditHarness.RunDuelEvent(79808, "harem_destroy", a1, MakeScopes(maleOwner, opp, a1, a2),
                Append(("aa3pBranch", branch)))
                .AssertSucceeded($"EraDuel_79808_harem_destroy(branch={branch})");
        }
    }

    [Test]
    public void AbyssActor_79809_Prep_All3Branches_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("PrepOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("PrepOpp", isMale: false);
        var actress = EraDuelEventAuditHarness.CreateActor("PrepActress", isMale: false);

        foreach (string branch in new[] { "0", "1", "2" })
        {
            EraDuelEventAuditHarness.RunDuelEvent(79809, "prep", actress, MakeScopes(owner, opp, null, actress),
                Append(("aaPrepBranch", branch)))
                .AssertSucceeded($"EraDuel_79809_prep(branch={branch})");
        }
    }

    // =========================================================================
    // PART 3: EraCrossSupport — All 11 Events
    // =========================================================================

    [Test]
    public void CrossSupport_39550_TailFitAndRelease_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("CrossOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("CrossOpp", isMale: false);
        var target = EraDuelEventAuditHarness.CreateActor("TailHost", isMale: false);

        EraDuelEventAuditHarness.RunDuelEvent(39550, "tail_fit", target, MakeScopes(owner, opp, null, target),
            Append(("duelCounters", "300"), ("skipClosing", "0")))
            .AssertSucceeded("EraDuel_39550_tail_fit_normal");

        EraDuelEventAuditHarness.RunDuelEvent(39550, "tail_fit", target, MakeScopes(owner, opp, null, target),
            Append(("duelCounters", "300"), ("skipClosing", "1")))
            .AssertSucceeded("EraDuel_39550_tail_fit_exempt");

        EraDuelEventAuditHarness.RunDuelEvent(39550, "tail_release", target, MakeScopes(owner, opp, null, target),
            Append(("duelCounters", "300")))
            .AssertSucceeded("EraDuel_39550_tail_release");
    }

    [Test]
    public void CrossSupport_39682_59560_79702_99710_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("CrossOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("CrossOpp", isMale: false);
        var target = EraDuelEventAuditHarness.CreateActor("CrossTarget", isMale: false);

        // 39682_tentacle_caress (normal 100 and Machine 200)
        EraDuelEventAuditHarness.RunDuelEvent(39682, "tentacle_caress", target, MakeScopes(owner, opp, null, target),
            Append(("duelCounters", "100")))
            .AssertSucceeded("EraDuel_39682_tentacle_caress_100");
        EraDuelEventAuditHarness.RunDuelEvent(39682, "tentacle_caress", target, MakeScopes(owner, opp, null, target),
            Append(("duelCounters", "200")))
            .AssertSucceeded("EraDuel_39682_tentacle_caress_200");

        // 59560_seedbed_copy
        EraDuelEventAuditHarness.RunDuelEvent(59560, "seedbed_copy", target, MakeScopes(owner, opp, null, target),
            Append(("duelCounters", "300")))
            .AssertSucceeded("EraDuel_59560_seedbed_copy");

        // 79702_painting_capture & 99710_painting_capture
        EraDuelEventAuditHarness.RunDuelEvent(79702, "painting_capture", target, MakeScopes(owner, opp, null, target),
            Append(("duelCounters", "300")))
            .AssertSucceeded("EraDuel_79702_painting_capture");
        EraDuelEventAuditHarness.RunDuelEvent(99710, "painting_capture", target, MakeScopes(owner, opp, null, target),
            Append(("duelCounters", "300")))
            .AssertSucceeded("EraDuel_99710_painting_capture");
    }

    [Test]
    public void CrossSupport_79920_TentacleSuit_All5Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("SuitOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("SuitOpp", isMale: false);
        var target = EraDuelEventAuditHarness.CreateActor("SuitHost", isMale: false);

        // suit_display (hand=50 and grave=100)
        EraDuelEventAuditHarness.RunDuelEvent(79920, "suit_display", target, MakeScopes(owner, opp, null, target),
            Append(("duelCounters", "50")))
            .AssertSucceeded("EraDuel_79920_suit_display_50");
        EraDuelEventAuditHarness.RunDuelEvent(79920, "suit_display", target, MakeScopes(owner, opp, null, target),
            Append(("duelCounters", "100")))
            .AssertSucceeded("EraDuel_79920_suit_display_100");

        // suit_equip & suit_equip_grave
        EraDuelEventAuditHarness.RunDuelEvent(79920, "suit_equip", target, MakeScopes(owner, opp, null, target),
            Append(("duelCounters", "150")))
            .AssertSucceeded("EraDuel_79920_suit_equip");
        EraDuelEventAuditHarness.RunDuelEvent(79920, "suit_equip_grave", target, MakeScopes(owner, opp, null, target),
            Append(("duelCounters", "150")))
            .AssertSucceeded("EraDuel_79920_suit_equip_grave");

        // suit_caress & suit_seedbed
        EraDuelEventAuditHarness.RunDuelEvent(79920, "suit_caress", target, MakeScopes(owner, opp, null, target),
            Append(("duelCounters", "50")))
            .AssertSucceeded("EraDuel_79920_suit_caress");
        EraDuelEventAuditHarness.RunDuelEvent(79920, "suit_seedbed", target, MakeScopes(owner, opp, null, target),
            Append(("duelCounters", "500")))
            .AssertSucceeded("EraDuel_79920_suit_seedbed");
    }

    // =========================================================================
    // PART 4: Live OcgDuel Lua Trigger Verification
    // =========================================================================

    [Test]
    public void Lua_Rogue_59865_59866_79875_99721_TriggersFire()
    {
        string lua = WrapLua(@"
Debug.AddCard(59865,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.AddCard(46986414,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(38033121,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(59866,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(79875,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(79875,0,0,LOCATION_SZONE,5,POS_FACEUP)
Debug.AddCard(99721,0,0,LOCATION_SZONE,1,POS_FACEDOWN)
");
        bool activatedMaster = false;
        bool activatedUnit = false;
        bool activatedEdict = false;
        bool endedTurn = false;

        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!activatedMaster)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 59865);
                    if (act >= 0) { activatedMaster = true; return p.Activate(act); }
                }
                if (!activatedUnit)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 59866);
                    if (act >= 0) { activatedUnit = true; return p.Activate(act); }
                }
                if (!activatedEdict)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 99721);
                    if (act >= 0) { activatedEdict = true; return p.Activate(act); }
                }
                if (!endedTurn)
                {
                    endedTurn = true;
                    return p.EndPhase();
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
                return p.Activatable.Any(a => a.Forced) ? p.Chain(0) : p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59865:capture", out _), "Expected duel:59865:capture");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59865:converted", out _), "Expected duel:59865:converted");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59866:lock", out _), "Expected duel:59866:lock");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59866:search", out _), "Expected duel:59866:search");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:99721:edict_master", out _), "Expected duel:99721:edict_master");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:99721:master", out _), "Expected duel:99721:master");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79875:feast", out _), "Expected duel:79875:feast");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79875:relics", out _), "Expected duel:79875:relics");
    }

    [Test]
    public void Lua_Rogue_59867_59868_TriggersFire()
    {
        // Bind 38033121 via 59865 to SS 59867 (Destroyer), then activate 59867 (locks + banishes opp card).
        string lua = WrapLua(@"
Debug.AddCard(59865,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.AddCard(46986414,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(38033121,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(59867,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(46986414,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
");
        bool didMaster = false;
        bool didDestroyer = false;

        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!didMaster)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 59865);
                    if (act >= 0) { didMaster = true; return p.Activate(act); }
                }
                if (!didDestroyer)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 59867);
                    if (act >= 0) { didDestroyer = true; return p.Activate(act); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59867:lock", out _), "Expected duel:59867:lock");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59867:destroy", out _), "Expected duel:59867:destroy");

        // Bind 38033121 via 59865 to SS 59868 (Interdictor), then activate 59868 (locks + recovers Rogue card from GY).
        string lua2 = WrapLua(@"
Debug.AddCard(59865,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.AddCard(46986414,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(38033121,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(79875,0,0,LOCATION_GRAVE,1,POS_FACEUP)
Debug.AddCard(59868,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
");
        bool didMaster2 = false;
        bool didInterdictor = false;

        var (_, hits2) = EraDuelEventAuditHarness.RunLuaScenario(lua2, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!didMaster2)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 59865);
                    if (act >= 0) { didMaster2 = true; return p.Activate(act); }
                }
                if (!didInterdictor)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 59868);
                    if (act >= 0) { didInterdictor = true; return p.Activate(act); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits2, "duel:59868:lock", out _), "Expected duel:59868:lock");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits2, "duel:59868:recover", out _), "Expected duel:59868:recover");
    }

    [Test]
    public void Lua_AbyssActor_79806_79808_79809_TriggersFire()
    {
        // 79806 (audition) & 79809 (prep)
        string lua1 = WrapLua(@"
Debug.AddCard(39873,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(79806,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(79809,0,0,LOCATION_HAND,1,POS_FACEDOWN)
Debug.AddCard(39874,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
");
        bool did79806 = false;
        bool did79809 = false;

        var (_, hits1) = EraDuelEventAuditHarness.RunLuaScenario(lua1, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!did79806)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 79806);
                    if (act >= 0) { did79806 = true; return p.Activate(act); }
                }
                if (!did79809)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 79809);
                    if (act >= 0) { did79809 = true; return p.Activate(act); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits1, "duel:79806:audition", out _), "Expected duel:79806:audition");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits1, "duel:79809:prep", out _), "Expected duel:79809:prep");

        // 79808 (harem)
        string lua2 = WrapLua(@"
Debug.AddCard(39873,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39874,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(79808,0,0,LOCATION_SZONE,0,POS_FACEDOWN)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
");
        bool did79808 = false;

        var (_, hits2) = EraDuelEventAuditHarness.RunLuaScenario(lua2, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!did79808)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 79808);
                    if (act >= 0) { did79808 = true; return p.Activate(act); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits2, "duel:79808:harem", out _), "Expected duel:79808:harem");
    }

    [Test]
    public void Lua_CrossSupport_39550_59560_TriggersFire()
    {
        // 39550 from Hand revives 59560 from GY -> emits 39550:tail_fit AND triggers 59560:seedbed_copy;
        // then 39550 in SZone activates -> emits 39550:tail_release.
        string lua = WrapLua(@"
Debug.AddCard(39550,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(59560,0,0,LOCATION_GRAVE,0,POS_FACEUP,true)
Debug.AddCard(38033121,1,1,LOCATION_DECK,0,POS_FACEDOWN)
");
        int actCount = 0;

        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int act = EraDuelEventAuditHarness.FindAct(p, 39550);
                if (act >= 0 && actCount < 2)
                {
                    actCount++;
                    return p.Activate(act);
                }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39550:tail_fit", out _), "Expected duel:39550:tail_fit");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59560:seedbed_copy", out _), "Expected duel:59560:seedbed_copy");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39550:tail_release", out _), "Expected duel:39550:tail_release");
    }

    [Test]
    public void Lua_CrossSupport_79702_99710_79920_39682_TriggersFire()
    {
        // 79702 (painting_capture)
        string lua79702 = WrapLua(@"
Debug.AddCard(79702,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(38033121,0,0,LOCATION_GRAVE,0,POS_FACEUP)
");
        bool did79702 = false;
        var (_, hits79702) = EraDuelEventAuditHarness.RunLuaScenario(lua79702, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!did79702)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 79702);
                    if (act >= 0) { did79702 = true; return p.Activate(act); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits79702, "duel:79702:painting_capture", out _), "Expected duel:79702:painting_capture");

        // 99710 (painting_capture)
        string lua99710 = WrapLua(@"
Debug.AddCard(99710,0,0,LOCATION_SZONE,0,POS_FACEDOWN)
Debug.AddCard(38033121,0,0,LOCATION_DECK,0,POS_FACEDOWN)
");
        bool did99710 = false;
        var (_, hits99710) = EraDuelEventAuditHarness.RunLuaScenario(lua99710, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!did99710)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 99710);
                    if (act >= 0) { did99710 = true; return p.Activate(act); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits99710, "duel:99710:painting_capture", out _), "Expected duel:99710:painting_capture");

        // 79920 (suit_equip on non-Tentacle Female, suit_display on Tentacle Female 59560)
        string lua79920 = WrapLua(@"
Debug.AddCard(79920,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(38033121,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
");
        bool did79920 = false;
        var (_, hits79920) = EraDuelEventAuditHarness.RunLuaScenario(lua79920, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!did79920)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 79920);
                    if (act >= 0) { did79920 = true; return p.Activate(act); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits79920, "duel:79920:suit_equip", out _), "Expected duel:79920:suit_equip");

        string lua79920Disp = WrapLua(@"
Debug.AddCard(79920,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(59560,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
");
        bool did79920Disp = false;
        var (_, hits79920Disp) = EraDuelEventAuditHarness.RunLuaScenario(lua79920Disp, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!did79920Disp)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 79920);
                    if (act >= 0) { did79920Disp = true; return p.Activate(act); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits79920Disp, "duel:79920:suit_display", out _), "Expected duel:79920:suit_display");

        // 39682 (Bacterian Tentacle): attack Female -> wrap equips to Female -> enter Main Phase 2 -> tentacle_caress
        string lua39682 = WrapLua(@"
Debug.AddCard(39682,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
");
        bool enteredBattle = false;
        bool attacked = false;
        bool enteredMain2 = false;
        var (_, hits39682) = EraDuelEventAuditHarness.RunLuaScenario(lua39682, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!enteredBattle && p.CanBattlePhase)
                {
                    enteredBattle = true;
                    return p.BattlePhase();
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!attacked)
                {
                    for (int i = 0; i < p.Attackers.Count; i++)
                        if (p.Attackers[i].Card.Code == 39682) { attacked = true; return p.Attack(i); }
                }
                if (!enteredMain2)
                {
                    enteredMain2 = true;
                    return p.Main2();
                }
                return p.EndPhase();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits39682, "duel:39682:tentacle_caress", out _), "Expected duel:39682:tentacle_caress");
    }
}
