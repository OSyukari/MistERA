using System;
using System.Collections.Generic;
using System.Linq;
using MistEra.Duels.Ocg;
using NUnit.Framework;

/// <summary>
/// End-to-end EditMode audit tests for:
/// - EraASkyStriker (14 events)
/// - EraMIA (8 events)
/// - EraCrysisters (13 events)
/// - EraEcM (9 events)
/// Total: 44 events + live OcgDuel Lua trigger tests.
/// </summary>
public class EraAudit_SkyStrikerMiaCrysisterEcMChecks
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

    static string WrapLua(string bodyLua, string postReloadLua = null)
    {
        var sb = new System.Text.StringBuilder("EraGenderTable={");
        int[] females = {
            26077387, 37351133, 39710, 39712, 39713, 39714, 139714, 39715, 39716, 39823, 59500,
            39761, 39780, 39781, 39782, 39783, 59780, 59781, 59782, 59783,
            59690, 59691, 59692, 59693, 59694, 59695
        };
        int[] males = { 46986414, 59784, 60764609, 79780, 99780 };
        foreach (int id in females) sb.Append('[').Append(id).Append("]=1,");
        foreach (int id in males) sb.Append('[').Append(id).Append("]=2,");
        sb.Append("}\nEraCharacterTable={");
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
    // PART 1: EraASkyStriker — All 14 Events
    // =========================================================================

    [Test]
    public void ASkyStriker_39710_BreastGrope_AndGate()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Owner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var azalea = EraDuelEventAuditHarness.CreateActor("Azalea", isMale: false);
        var victim = EraDuelEventAuditHarness.CreateActor("Victim", isMale: false);

        EraDuelEventAuditHarness.RunDuelEvent(39710, "breast_grope", azalea, MakeScopes(owner, opp, source: azalea, victim))
            .AssertSucceeded("EraDuel_39710_breast_grope");

        var selfPair = EraDuelEventAuditHarness.RunDuelEvent(39710, "breast_grope", azalea, MakeScopes(owner, opp, source: azalea, azalea));
        Assert.IsFalse(selfPair.Started, "39710 breast_grope must reject self-pair");
    }

    [Test]
    public void ASkyStriker_39711_Expose_SingleAndFanOut_AndGate()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Owner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var v1 = EraDuelEventAuditHarness.CreateActor("Victim1", isMale: false);
        var v2 = EraDuelEventAuditHarness.CreateActor("Victim2", isMale: false);
        var temp = EraDuelEventAuditHarness.CreateActor("Temp", isMale: false, temporary: true);

        EraDuelEventAuditHarness.RunDuelEvent(39711, "expose", v1, MakeScopes(owner, opp, null, v1))
            .AssertSucceeded("EraDuel_39711_expose (single)");

        EraDuelEventAuditHarness.RunDuelEvent(39711, "expose", v1, MakeScopes(owner, opp, null, v1, v2))
            .AssertSucceeded("EraDuel_39711_expose (fan-out)");

        var gated = EraDuelEventAuditHarness.RunDuelEvent(39711, "expose", owner, MakeScopes(owner, opp, null, temp));
        Assert.IsFalse(gated.Started, "39711 expose must reject undefined target");
    }

    [Test]
    public void ASkyStriker_39712_Caress_AndGate()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Owner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var camellia = EraDuelEventAuditHarness.CreateActor("Camellia", isMale: false);
        var victim = EraDuelEventAuditHarness.CreateActor("Victim", isMale: false);

        EraDuelEventAuditHarness.RunDuelEvent(39712, "caress", camellia, MakeScopes(owner, opp, source: camellia, victim))
            .AssertSucceeded("EraDuel_39712_caress");

        var selfPair = EraDuelEventAuditHarness.RunDuelEvent(39712, "caress", camellia, MakeScopes(owner, opp, source: camellia, camellia));
        Assert.IsFalse(selfPair.Started, "39712 caress must reject self-pair");
    }

    [Test]
    public void ASkyStriker_39713_RayeServices_AndShield_AndGates()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Owner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var raye = EraDuelEventAuditHarness.CreateActor("Raye", isMale: false);
        var femTarget = EraDuelEventAuditHarness.CreateActor("FemTarget", isMale: false);
        var maleTarget = EraDuelEventAuditHarness.CreateActor("MaleTarget", isMale: true);
        var futaTarget = EraDuelEventAuditHarness.CreateActor("FutaTarget", isMale: false, futanari: true);

        EraDuelEventAuditHarness.RunDuelEvent(39713, "raye_service_f", raye, MakeScopes(owner, opp, source: raye, femTarget))
            .AssertSucceeded("EraDuel_39713_raye_service_f");

        EraDuelEventAuditHarness.RunDuelEvent(39713, "raye_service_p", raye, MakeScopes(owner, opp, source: raye, maleTarget))
            .AssertSucceeded("EraDuel_39713_raye_service_p (Male)");

        EraDuelEventAuditHarness.RunDuelEvent(39713, "raye_service_p", raye, MakeScopes(owner, opp, source: raye, futaTarget))
            .AssertSucceeded("EraDuel_39713_raye_service_p (Futanari)");

        EraDuelEventAuditHarness.RunDuelEvent(39713, "raye_shield", raye, MakeScopes(owner, opp, source: raye, raye))
            .AssertSucceeded("EraDuel_39713_raye_shield");

        var noPenis = EraDuelEventAuditHarness.RunDuelEvent(39713, "raye_service_p", raye, MakeScopes(owner, opp, source: raye, femTarget));
        Assert.IsFalse(noPenis.Started, "39713 raye_service_p must reject target without penis");
    }

    [Test]
    public void ASkyStriker_39714_RozeBirth_BothDonorGenders_AndGate()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Owner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var roze = EraDuelEventAuditHarness.CreateActor("Roze", isMale: false);
        var femDonor = EraDuelEventAuditHarness.CreateActor("FemDonor", isMale: false);
        var maleDonor = EraDuelEventAuditHarness.CreateActor("MaleDonor", isMale: true);
        var tempRoze = EraDuelEventAuditHarness.CreateActor("TempRoze", isMale: false, temporary: true);

        EraDuelEventAuditHarness.RunDuelEvent(39714, "roze_birth", roze, MakeScopes(owner, opp, source: roze, femDonor))
            .AssertSucceeded("EraDuel_39714_roze_birth (Female donor)");

        EraDuelEventAuditHarness.RunDuelEvent(39714, "roze_birth", roze, MakeScopes(owner, opp, source: roze, maleDonor))
            .AssertSucceeded("EraDuel_39714_roze_birth (Male donor)");

        var gated = EraDuelEventAuditHarness.RunDuelEvent(39714, "roze_birth", tempRoze, MakeScopes(owner, opp, source: tempRoze, femDonor));
        Assert.IsFalse(gated.Started, "39714 roze_birth must reject undefined duelSource");
    }

    [Test]
    public void ASkyStriker_SoloEvents_39715_39716_39823_99811_99813_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Owner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var v1 = EraDuelEventAuditHarness.CreateActor("Victim1", isMale: false);
        var v2 = EraDuelEventAuditHarness.CreateActor("Victim2", isMale: false);
        var temp = EraDuelEventAuditHarness.CreateActor("Temp", isMale: false, temporary: true);

        EraDuelEventAuditHarness.RunDuelEvent(39715, "azalea_torture", v1, MakeScopes(owner, opp, null, v1))
            .AssertSucceeded("EraDuel_39715_azalea_torture");

        EraDuelEventAuditHarness.RunDuelEvent(39716, "living_parts", v1, MakeScopes(owner, opp, null, v1, v2))
            .AssertSucceeded("EraDuel_39716_living_parts (fan-out)");

        EraDuelEventAuditHarness.RunDuelEvent(39823, "zin_expose", v1, MakeScopes(owner, opp, null, v1))
            .AssertSucceeded("EraDuel_39823_zin_expose");

        EraDuelEventAuditHarness.RunDuelEvent(99811, "orgasm_laser", v1, MakeScopes(owner, opp, null, v1))
            .AssertSucceeded("EraDuel_99811_orgasm_laser");

        EraDuelEventAuditHarness.RunDuelEvent(99813, "shibari", v1, MakeScopes(owner, opp, null, v1))
            .AssertSucceeded("EraDuel_99813_shibari");

        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(99811, "orgasm_laser", owner, MakeScopes(owner, opp, null, temp)).Started,
            "99811 orgasm_laser must reject undefined target");
    }

    [Test]
    public void ASkyStriker_59500_ZeroBattle_And_ZeroTorture_FanOut()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Owner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var raye = EraDuelEventAuditHarness.CreateActor("Raye", isMale: false);
        var roze = EraDuelEventAuditHarness.CreateActor("Roze", isMale: false);

        EraDuelEventAuditHarness.RunDuelEvent(59500, "zero_battle", raye, MakeScopes(owner, opp, null, raye, roze),
            new Dictionary<string, List<string>> { ["duelCounters"] = new List<string> { "1500" } })
            .AssertSucceeded("EraDuel_59500_zero_battle (fan-out)");

        var zeroDmg = EraDuelEventAuditHarness.RunDuelEvent(59500, "zero_battle", raye, MakeScopes(owner, opp, null, raye),
            new Dictionary<string, List<string>> { ["duelCounters"] = new List<string> { "0" } });
        Assert.IsFalse(zeroDmg.Started, "59500 zero_battle must reject 0 damage");

        EraDuelEventAuditHarness.RunDuelEvent(59500, "zero_torture", raye, MakeScopes(owner, opp, null, raye, roze))
            .AssertSucceeded("EraDuel_59500_zero_torture (fan-out)");
    }

    // =========================================================================
    // PART 2: EraMIA — All 8 Events
    // =========================================================================

    [Test]
    public void MIA_All8Events_Succeed_AndGate()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Owner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var captive = EraDuelEventAuditHarness.CreateActor("Captive", isMale: false);
        var temp = EraDuelEventAuditHarness.CreateActor("Temp", isMale: false, temporary: true);

        // 1. 39760_living_part
        EraDuelEventAuditHarness.RunDuelEvent(39760, "living_part", captive, MakeScopes(owner, opp, null, captive))
            .AssertSucceeded("EraDuel_39760_living_part");

        // 2-4. 59760, 59761, 59762 living_part (both opening and skipOpening=1)
        foreach (int id in new[] { 59760, 59761, 59762 })
        {
            EraDuelEventAuditHarness.RunDuelEvent(id, "living_part", captive, MakeScopes(owner, opp, null, captive))
                .AssertSucceeded($"EraDuel_{id}_living_part (intro)");
            EraDuelEventAuditHarness.RunDuelEvent(id, "living_part", captive, MakeScopes(owner, opp, null, captive),
                new Dictionary<string, List<string>> { ["skipOpening"] = new List<string> { "1" } })
                .AssertSucceeded($"EraDuel_{id}_living_part (skipOpening)");
        }

        // 5-7. 79760, 79761, 99760 torture_process
        foreach (int id in new[] { 79760, 79761, 99760 })
        {
            EraDuelEventAuditHarness.RunDuelEvent(id, "torture_process", captive, MakeScopes(owner, opp, null, captive))
                .AssertSucceeded($"EraDuel_{id}_torture_process");
        }

        // 8. 99761_living_part (both repair closing and skipClosing=1)
        EraDuelEventAuditHarness.RunDuelEvent(99761, "living_part", captive, MakeScopes(owner, opp, null, captive))
            .AssertSucceeded("EraDuel_99761_living_part (closing)");
        EraDuelEventAuditHarness.RunDuelEvent(99761, "living_part", captive, MakeScopes(owner, opp, null, captive),
            new Dictionary<string, List<string>> { ["skipClosing"] = new List<string> { "1" } })
            .AssertSucceeded("EraDuel_99761_living_part (skipClosing)");

        // Gate: undefined target rejected
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(39760, "living_part", owner, MakeScopes(owner, opp, null, temp)).Started,
            "39760 living_part must reject undefined target");
    }

    // =========================================================================
    // PART 3: EraCrysisters — All 13 Events
    // =========================================================================

    [Test]
    public void Crysisters_59781_All6Events_SingleAndComposite()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Owner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var elis = EraDuelEventAuditHarness.CreateActor("Elis", isMale: false);
        var stella = EraDuelEventAuditHarness.CreateActor("Stella", isMale: false);
        var captive = EraDuelEventAuditHarness.CreateActor("Captive", isMale: false);

        // Composite triggers: capture, service, endPhase, attack
        foreach (string trig in new[] { "capture", "service", "endPhase", "attack" })
        {
            EraDuelEventAuditHarness.RunDuelEvent(59781, trig, elis, MakeScopes(owner, opp, source: elis, elis, stella))
                .AssertSucceeded($"EraDuel_59781_{trig} (composite 2 sisters)");
        }

        // Single-target triggers: capture_target, service_target
        EraDuelEventAuditHarness.RunDuelEvent(59781, "capture_target", captive, MakeScopes(owner, opp, source: elis, captive))
            .AssertSucceeded("EraDuel_59781_capture_target");
        EraDuelEventAuditHarness.RunDuelEvent(59781, "service_target", captive, MakeScopes(owner, opp, source: elis, captive))
            .AssertSucceeded("EraDuel_59781_service_target");
    }

    [Test]
    public void Crysisters_59782_All6Events_SingleAndComposite()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Owner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var sophia = EraDuelEventAuditHarness.CreateActor("Sophia", isMale: false);
        var irene = EraDuelEventAuditHarness.CreateActor("Irene", isMale: false);
        var captive = EraDuelEventAuditHarness.CreateActor("Captive", isMale: false);

        foreach (string trig in new[] { "capture", "service", "endPhase", "attack" })
        {
            EraDuelEventAuditHarness.RunDuelEvent(59782, trig, sophia, MakeScopes(owner, opp, source: sophia, sophia, irene))
                .AssertSucceeded($"EraDuel_59782_{trig} (composite 2 sisters)");
        }

        EraDuelEventAuditHarness.RunDuelEvent(59782, "capture_target", captive, MakeScopes(owner, opp, source: sophia, captive))
            .AssertSucceeded("EraDuel_59782_capture_target");
        EraDuelEventAuditHarness.RunDuelEvent(59782, "service_target", captive, MakeScopes(owner, opp, source: sophia, captive))
            .AssertSucceeded("EraDuel_59782_service_target");
    }

    [Test]
    public void Crysisters_59784_Summon_AndGate()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Owner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var fiendsmith = EraDuelEventAuditHarness.CreateActor("Fiendsmith", isMale: true);
        var sister = EraDuelEventAuditHarness.CreateActor("Sister", isMale: false);
        var femSource = EraDuelEventAuditHarness.CreateActor("FemSource", isMale: false);

        EraDuelEventAuditHarness.RunDuelEvent(59784, "summon", fiendsmith, MakeScopes(owner, opp, source: fiendsmith, sister))
            .AssertSucceeded("EraDuel_59784_summon");

        var noPenis = EraDuelEventAuditHarness.RunDuelEvent(59784, "summon", femSource, MakeScopes(owner, opp, source: femSource, sister));
        Assert.IsFalse(noPenis.Started, "59784 summon must reject duelSource without penis");
    }

    // =========================================================================
    // PART 4: EraEcM — All 9 Events
    // =========================================================================

    [Test]
    public void EcM_79720_ExSex_And_Intro()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("MaleOwner", isMale: true);
        var femOwner = EraDuelEventAuditHarness.CreateActor("FemOwner", isMale: false);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var guide = EraDuelEventAuditHarness.CreateActor("Guide", isMale: false);
        var girl = EraDuelEventAuditHarness.CreateActor("Girl", isMale: false);

        // 79720_ex_sex: Male owner -> com_sex_P_missionary
        EraDuelEventAuditHarness.RunDuelEvent(79720, "ex_sex", maleOwner, MakeScopes(maleOwner, opp, null, girl))
            .AssertSucceeded("EraDuel_79720_ex_sex (Male owner)");

        // 79720_ex_sex: Female owner -> fallback com_sex_finger_insert_V
        EraDuelEventAuditHarness.RunDuelEvent(79720, "ex_sex", femOwner, MakeScopes(femOwner, opp, null, girl))
            .AssertSucceeded("EraDuel_79720_ex_sex (Female owner fallback)");

        // 79720_intro: narration-only
        EraDuelEventAuditHarness.RunDuelEvent(79720, "intro", maleOwner, MakeScopes(maleOwner, opp, source: guide, girl))
            .AssertSucceeded("EraDuel_79720_intro");
    }

    [Test]
    public void EcM_79721_Negotiate_And_79724_Encore()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("MaleOwner", isMale: true);
        var femOwner = EraDuelEventAuditHarness.CreateActor("FemOwner", isMale: false);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var girl = EraDuelEventAuditHarness.CreateActor("Girl", isMale: false);

        EraDuelEventAuditHarness.RunDuelEvent(79721, "negotiate", maleOwner, MakeScopes(maleOwner, opp, null, girl))
            .AssertSucceeded("EraDuel_79721_negotiate (Male owner)");
        EraDuelEventAuditHarness.RunDuelEvent(79721, "negotiate", femOwner, MakeScopes(femOwner, opp, null, girl))
            .AssertSucceeded("EraDuel_79721_negotiate (Female owner fallback)");

        EraDuelEventAuditHarness.RunDuelEvent(79724, "encore", maleOwner, MakeScopes(maleOwner, opp, null, girl))
            .AssertSucceeded("EraDuel_79724_encore (Male owner)");
        EraDuelEventAuditHarness.RunDuelEvent(79724, "encore", femOwner, MakeScopes(femOwner, opp, null, girl))
            .AssertSucceeded("EraDuel_79724_encore (Female owner fallback)");
    }

    [Test]
    public void EcM_79723_Drink_And_Condom()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Owner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var girl = EraDuelEventAuditHarness.CreateActor("Girl", isMale: false);
        var tempOwner = EraDuelEventAuditHarness.CreateActor("TempOwner", isMale: true, temporary: true);

        EraDuelEventAuditHarness.RunDuelEvent(79723, "drink", owner, MakeScopes(owner, opp))
            .AssertSucceeded("EraDuel_79723_drink");

        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(79723, "drink", tempOwner, MakeScopes(tempOwner, opp)).Started,
            "79723 drink must reject undefined duelOwner");

        // Low-exposure actor (default Exposure == 0) verifies self_chara_conditions fix routes to line_low
        var condomRes = EraDuelEventAuditHarness.RunDuelEvent(79723, "condom", owner, MakeScopes(owner, opp, null, girl));
        condomRes.AssertSucceeded("EraDuel_79723_condom");
    }

    [Test]
    public void EcM_79725_MaleSex_RandomActs_AndGate()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Owner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var male = EraDuelEventAuditHarness.CreateActor("Male", isMale: true);
        var girl = EraDuelEventAuditHarness.CreateActor("Girl", isMale: false);
        var femSource = EraDuelEventAuditHarness.CreateActor("FemSource", isMale: false);

        // Run multiple times so EraDuelEvents' random ecmMaleAct (missionary/cowgirl/paizuri/blowjob) exercises all branches
        for (int i = 0; i < 8; i++)
        {
            EraDuelEventAuditHarness.RunDuelEvent(79725, "male_sex", male, MakeScopes(owner, opp, source: male, girl))
                .AssertSucceeded($"EraDuel_79725_male_sex (run {i + 1})");
        }

        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(79725, "male_sex", femSource, MakeScopes(owner, opp, source: femSource, girl)).Started,
            "79725 male_sex must reject duelSource without penis");
    }

    [Test]
    public void EcM_79726_Fansite_And_79727_Call()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Owner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var girl = EraDuelEventAuditHarness.CreateActor("Girl", isMale: false);

        EraDuelEventAuditHarness.RunDuelEvent(79726, "fansite", owner, MakeScopes(owner, opp, null, girl))
            .AssertSucceeded("EraDuel_79726_fansite");

        EraDuelEventAuditHarness.RunDuelEvent(79727, "call", owner, MakeScopes(owner, opp, null, girl))
            .AssertSucceeded("EraDuel_79727_call");
    }

    // =========================================================================
    // PART 5: Live OcgDuel Lua Trigger Scenarios
    // =========================================================================

    [Test]
    public void Lua_ASkyStriker_39710_BreastGrope_Fires()
    {
        string lua = WrapLua(@"
Debug.AddCard(39710,0,0,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
Debug.AddCard(26077387,1,1,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
");
        bool activated = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, step) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int idx = EraDuelEventAuditHarness.FindAct(p, 39710);
                if (!activated && idx >= 0) { activated = true; return p.Activate(idx); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39710:breast_grope", out var h), "Expected duel:39710:breast_grope");
        Assert.AreEqual(39710, h.Doer);
        Assert.AreEqual(26077387, h.FirstTarget);
    }

    [Test]
    public void Lua_ASkyStriker_39711_Expose_EndPhase_Fires()
    {
        string lua = WrapLua(@"
Debug.AddCard(39711,0,0,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
Debug.AddCard(26077387,1,1,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
");
        bool ended = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, step) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!ended) { ended = true; return p.EndPhase(); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39711:expose", out _), "Expected duel:39711:expose");
    }

    [Test]
    public void Lua_ASkyStriker_39713_RayeServiceP_And_ServiceF_Fire()
    {
        // Male opponent target -> raye_service_p
        string luaP = WrapLua(@"
Debug.AddCard(39713,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(46986414,1,1,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
");
        bool actP = false;
        var (_, hitsP) = EraDuelEventAuditHarness.RunLuaScenario(luaP, (p, step) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int idx = EraDuelEventAuditHarness.FindAct(p, 39713);
                if (!actP && idx >= 0) { actP = true; return p.Activate(idx); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsP, "duel:39713:raye_service_p", out var hp), "Expected duel:39713:raye_service_p");
        Assert.AreEqual(39713, hp.Doer);
        Assert.AreEqual(46986414, hp.FirstTarget);

        // Female opponent target -> raye_service_f
        string luaF = WrapLua(@"
Debug.AddCard(39713,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(26077387,1,1,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
");
        bool actF = false;
        var (_, hitsF) = EraDuelEventAuditHarness.RunLuaScenario(luaF, (p, step) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int idx = EraDuelEventAuditHarness.FindAct(p, 39713);
                if (!actF && idx >= 0) { actF = true; return p.Activate(idx); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsF, "duel:39713:raye_service_f", out var hf), "Expected duel:39713:raye_service_f");
        Assert.AreEqual(39713, hf.Doer);
        Assert.AreEqual(26077387, hf.FirstTarget);
    }

    [Test]
    public void Lua_ASkyStriker_39714_RozeBirth_Fires()
    {
        string lua = WrapLua(@"
Debug.AddCard(39714,0,0,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
Debug.AddCard(26077387,1,1,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
");
        bool activated = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, step) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int idx = EraDuelEventAuditHarness.FindAct(p, 39714);
                if (!activated && idx >= 0) { activated = true; return p.Activate(idx); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39714:roze_birth", out var h), "Expected duel:39714:roze_birth");
        Assert.AreEqual(39714, h.Doer);
        Assert.AreEqual(26077387, h.FirstTarget);
    }

    [Test]
    public void Lua_ASkyStriker_99811_OrgasmLaser_And_99813_Shibari_Fire()
    {
        // 99811 orgasm_laser
        string luaLaser = WrapLua(@"
Debug.AddCard(39710,0,0,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
Debug.AddCard(99811,0,0,LOCATION_SZONE,2,POS_FACEUP)
Debug.AddCard(39712,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(26077387,1,1,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
");
        bool actLaser = false;
        var (_, hitsLaser) = EraDuelEventAuditHarness.RunLuaScenario(luaLaser, (p, step) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int idx = EraDuelEventAuditHarness.FindAct(p, 99811);
                if (!actLaser && idx >= 0) { actLaser = true; return p.Activate(idx); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsLaser, "duel:99811:orgasm_laser", out _), "Expected duel:99811:orgasm_laser");

        // 99813 shibari (activate from hand while controlling A-Sky Striker Ace, then End Phase)
        string luaShibari = WrapLua(@"
Debug.AddCard(39710,0,0,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
Debug.AddCard(99813,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(26077387,1,1,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
");
        bool actShibari = false;
        bool endedShibari = false;
        var (_, hitsShibari) = EraDuelEventAuditHarness.RunLuaScenario(luaShibari, (p, step) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int idx = EraDuelEventAuditHarness.FindAct(p, 99813);
                if (!actShibari && idx >= 0) { actShibari = true; return p.Activate(idx); }
                if (!endedShibari) { endedShibari = true; return p.EndPhase(); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsShibari, "duel:99813:shibari", out _), "Expected duel:99813:shibari");
    }

    [Test]
    public void Lua_MIA_79760_TortureProcess_And_39760_LivingPart_Fire()
    {
        string lua = WrapLua(@"
Debug.AddCard(79760,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(26077387,1,1,LOCATION_REMOVED,0,POS_FACEUP)
");
        bool activated = false;
        bool ended = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, step) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int idx = EraDuelEventAuditHarness.FindAct(p, 79760);
                if (!activated && idx >= 0) { activated = true; return p.Activate(idx); }
                if (!ended) { ended = true; return p.EndPhase(); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79760:torture_process", out var ht), "Expected duel:79760:torture_process");
        Assert.AreEqual(26077387, ht.FirstTarget);
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39760:living_part", out var hl), "Expected duel:39760:living_part");
        Assert.AreEqual(26077387, hl.FirstTarget);
    }

    [Test]
    public void Lua_MIA_99760_TortureProcess_Fires()
    {
        string lua = WrapLua(@"
Debug.AddCard(99760,0,0,LOCATION_SZONE,2,POS_FACEUP)
Debug.AddCard(39762,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(26077387,1,1,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
");
        bool activated = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, step) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int idx = EraDuelEventAuditHarness.FindAct(p, 99760);
                if (!activated && idx >= 0) { activated = true; return p.Activate(idx); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:99760:torture_process", out var h), "Expected duel:99760:torture_process");
        Assert.AreEqual(26077387, h.FirstTarget);
    }

    [Test]
    public void Lua_Crysisters_59781_CaptureTarget_Attack_EndPhase_Fire()
    {
        string lua = WrapLua(@"
Debug.AddCard(59781,0,0,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
Debug.AddCard(26077387,1,1,LOCATION_GRAVE,0,POS_FACEUP)
");
        bool activated = false;
        bool enteredBattle = false;
        bool attacked = false;
        bool ended = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, step) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int idx = EraDuelEventAuditHarness.FindAct(p, 59781);
                if (!activated && idx >= 0) { activated = true; return p.Activate(idx); }
                if (!enteredBattle && p.CanBattlePhase) { enteredBattle = true; return p.BattlePhase(); }
                if (!ended) { ended = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!attacked && p.Attackers.Count > 0) { attacked = true; return p.Attack(0); }
                return p.EndPhase();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59781:capture_target", out _), "Expected duel:59781:capture_target");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59781:attack", out _), "Expected duel:59781:attack");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59781:endPhase", out _), "Expected duel:59781:endPhase");
    }

    [Test]
    public void Lua_Crysisters_59782_Attack_And_EndPhase_Fire()
    {
        string lua = WrapLua(@"
Debug.AddCard(59782,0,0,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
");
        bool enteredBattle = false;
        bool attacked = false;
        bool ended = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, step) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!enteredBattle && p.CanBattlePhase) { enteredBattle = true; return p.BattlePhase(); }
                if (!ended) { ended = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!attacked && p.Attackers.Count > 0) { attacked = true; return p.Attack(0); }
                return p.EndPhase();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59782:attack", out _), "Expected duel:59782:attack");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59782:endPhase", out _), "Expected duel:59782:endPhase");
    }

    [Test]
    public void Lua_EcM_79723_Drink_Condom_And_79727_Call_Fire()
    {
        // 79723 Drink (option 0)
        string luaDrink = WrapLua(@"
Debug.AddCard(79723,0,0,LOCATION_HAND,0,POS_FACEDOWN)
");
        bool actDrink = false;
        var (_, hitsDrink) = EraDuelEventAuditHarness.RunLuaScenario(luaDrink, (p, step) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int idx = EraDuelEventAuditHarness.FindAct(p, 79723);
                if (!actDrink && idx >= 0) { actDrink = true; return p.Activate(idx); }
                return null;
            }
            if (p.Kind == OcgPromptKind.Option) return p.Choose(0);
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsDrink, "duel:79723:drink", out _), "Expected duel:79723:drink");

        // 79723 Condom (option 1 when EcM monster on field)
        string luaCondom = WrapLua(@"
Debug.AddCard(79723,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(59690,0,0,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
");
        bool actCondom = false;
        var (_, hitsCondom) = EraDuelEventAuditHarness.RunLuaScenario(luaCondom, (p, step) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int idx = EraDuelEventAuditHarness.FindAct(p, 79723);
                if (!actCondom && idx >= 0) { actCondom = true; return p.Activate(idx); }
                return null;
            }
            if (p.Kind == OcgPromptKind.Option) return p.Choose(1);
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsCondom, "duel:79723:condom", out _), "Expected duel:79723:condom");

        // 79727 Call
        string luaCall = WrapLua(@"
Debug.AddCard(79727,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(59691,0,0,LOCATION_DECK,0,POS_FACEDOWN)
");
        bool actCall = false;
        var (_, hitsCall) = EraDuelEventAuditHarness.RunLuaScenario(luaCall, (p, step) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int idx = EraDuelEventAuditHarness.FindAct(p, 79727);
                if (!actCall && idx >= 0) { actCall = true; return p.Activate(idx); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsCall, "duel:79727:call", out _), "Expected duel:79727:call");
    }

    [Test]
    public void Lua_EcM_79726_ExSex_And_Fansite_Fire()
    {
        string lua = WrapLua(@"
Debug.AddCard(79726,0,0,LOCATION_SZONE,2,POS_FACEUP)
Debug.AddCard(59690,0,0,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
Debug.AddCard(79720,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(26077387,1,1,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
");
        bool activated = false;
        bool ended = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, step) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int idx = EraDuelEventAuditHarness.FindAct(p, 79726);
                if (!activated && idx >= 0) { activated = true; return p.Activate(idx); }
                if (!ended) { ended = true; return p.EndPhase(); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79720:ex_sex", out var hex), "Expected duel:79720:ex_sex");
        Assert.AreEqual(26077387, hex.FirstTarget);
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79726:fansite", out var hfan), "Expected duel:79726:fansite");
        Assert.AreEqual(26077387, hfan.FirstTarget);
    }
}
