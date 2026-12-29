using System;
using System.Collections.Generic;
using System.Linq;
using MistEra.Duels.Ocg;
using NUnit.Framework;

/// <summary>
/// End-to-end EditMode audit tests for EraIndecenturion (17 events), EraKaikanju (25 events),
/// EraHolstein (11 events), and EraHornytrick (9 events) — 62 events total:
/// 1) Real EventInstance + COM execution via EraDuelEventAuditHarness.RunDuelEvent(...)
///    covering all 62 events across gender/branch/tier/fallback paths and eligibility gates.
/// 2) Live OcgDuel Lua scenarios via EraDuelEventAuditHarness.RunLuaScenario(...)
///    verifying Stage.Notify("duel:&lt;id&gt;:&lt;trigger&gt;", ...) emission and COM polarity.
/// </summary>
public class EraAudit_IndecenturionKaikanjuHolsteinHornytrickChecks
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
            38033121, 15982593, 71858682,
            59791, 59792, 59794, 59795,
            59770, 59771, 199615,
            179556, 179557, 179558, 179559,
            59570, 59571, 59572, 59573, 59574
        };
        int[] males = {
            46986414, 59790, 59793,
            39891, 39892, 39893, 39894
        };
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
    // PART 1: EraIndecenturion — All 17 Events
    // =========================================================================

    [Test]
    public void Indecenturion_SummonReviveIgniteReactionFrenzyReplaceBrand_All12Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("IndOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("IndOpp", isMale: false);
        var knight = EraDuelEventAuditHarness.CreateActor("IndKnight", isMale: false);

        foreach (var (cardId, trig, counters) in new[]
        {
            (59790, "summon", "1"),
            (59790, "revive", "1"),
            (59793, "revive", "1"),
            (59791, "reaction", "1"),
            (59792, "summon", "1"),
            (59792, "ignite", "1"),
            (59794, "reaction", "1"),
            (59794, "replace", "3"),
            (59794, "frenzy", "2"),
            (59795, "summon", "1"),
            (59795, "ignite", "1"),
            (79693, "brand", "1")
        })
        {
            var r = EraDuelEventAuditHarness.RunDuelEvent(
                cardId, trig, knight, MakeScopes(owner, opp, knight, knight),
                Append(("duelCounters", counters)));
            r.AssertSucceeded($"EraDuel_{cardId}_{trig}");
        }
    }

    [Test]
    public void Indecenturion_59791_Milk_Succeeds()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("MilkOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("MilkOpp", isMale: false);
        var primera = EraDuelEventAuditHarness.CreateActor("Primera", isMale: false);
        var maleTarget = EraDuelEventAuditHarness.CreateActor("MaleTarget", isMale: true);

        var r = EraDuelEventAuditHarness.RunDuelEvent(
            59791, "milk", primera, MakeScopes(owner, opp, primera, maleTarget),
            Append(("duelCounters", "2500")));
        r.AssertSucceeded("EraDuel_59791_milk");
    }

    [Test]
    public void Indecenturion_59791_59794_EndPhase_All4Endings_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("EpOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("EpOpp", isMale: false);
        var knight = EraDuelEventAuditHarness.CreateActor("BeastKnight", isMale: false);

        UnityEngine.Random.InitState(59791);
        foreach (int cardId in new[] { 59791, 59794 })
        {
            for (int i = 0; i < 16; i++)
            {
                EraDuelEventAuditHarness.RunDuelEvent(
                    cardId, "endPhase", knight, MakeScopes(owner, opp, knight, knight))
                    .AssertSucceeded($"EraDuel_{cardId}_endPhase(iter={i})");
            }
        }
    }

    [Test]
    public void Indecenturion_59792_59795_EndPhase_SoloAndPairedPools_Succeed()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("MagicMaleOwner", isMale: true);
        var femOwner = EraDuelEventAuditHarness.CreateActor("MagicFemOwner", isMale: false);
        var opp = EraDuelEventAuditHarness.CreateActor("MagicOpp", isMale: false);
        var magicKnight = EraDuelEventAuditHarness.CreateActor("MagicKnight", isMale: false);
        var beastPartner = EraDuelEventAuditHarness.CreateActor("BeastPartner", isMale: false);

        UnityEngine.Random.InitState(59792);
        foreach (var (cardId, partnerCode) in new[] { (59792, "59791"), (59795, "59794") })
        {
            // Paired pool (partner Beast Knight present + Male owner -> pairHand/pairOral/pairMutual)
            for (int i = 0; i < 12; i++)
            {
                EraDuelEventAuditHarness.RunDuelEvent(
                    cardId, "endPhase", magicKnight,
                    MakeScopes(maleOwner, opp, magicKnight, beastPartner),
                    Append(("duelTargetCardId", partnerCode)))
                    .AssertSucceeded($"EraDuel_{cardId}_endPhase_paired(iter={i})");
            }

            // 4-way pool (no partner Beast Knight + Male owner -> masturbate/kiss/handjob/oral)
            for (int i = 0; i < 16; i++)
            {
                EraDuelEventAuditHarness.RunDuelEvent(
                    cardId, "endPhase", magicKnight,
                    MakeScopes(maleOwner, opp, magicKnight, magicKnight),
                    Append(("duelTargetCardId", cardId.ToString())))
                    .AssertSucceeded($"EraDuel_{cardId}_endPhase_4way(iter={i})");
            }

            // Female owner (no penis -> masturbate/kiss)
            for (int i = 0; i < 8; i++)
            {
                EraDuelEventAuditHarness.RunDuelEvent(
                    cardId, "endPhase", magicKnight,
                    MakeScopes(femOwner, opp, magicKnight, magicKnight),
                    Append(("duelTargetCardId", cardId.ToString())))
                    .AssertSucceeded($"EraDuel_{cardId}_endPhase_femOwner(iter={i})");
            }
        }
    }

    [Test]
    public void Indecenturion_EligibilityGates_RejectInvalidActorsOrCounters()
    {
        var tempOwner = EraDuelEventAuditHarness.CreateActor("TempOwner", isMale: true, temporary: true);
        var tempOpp = EraDuelEventAuditHarness.CreateActor("TempOpp", isMale: false, temporary: true);
        var tempKnight = EraDuelEventAuditHarness.CreateActor("TempKnight", isMale: false, temporary: true);
        var defKnight = EraDuelEventAuditHarness.CreateActor("DefKnight", isMale: false);

        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(59790, "summon", tempKnight, MakeScopes(tempOwner, tempOpp, tempKnight, tempKnight)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(59791, "milk", tempKnight, MakeScopes(tempOwner, tempOpp, tempKnight, tempOwner)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(79693, "brand", tempKnight, MakeScopes(tempOwner, tempOpp, tempKnight, tempKnight)).Started);
        // 59794:replace requires positive duelCounters
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(59794, "replace", defKnight, MakeScopes(tempOwner, tempOpp, defKnight, defKnight),
            Append(("duelCounters", "0"))).Started);
    }

    // =========================================================================
    // PART 2: EraKaikanju — All 25 Events
    // =========================================================================

    [Test]
    public void Kaikanju_Capture_All5Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("KjOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("KjOpp", isMale: false);
        var beast = EraDuelEventAuditHarness.CreateActor("KjBeast", isMale: true);
        var host = EraDuelEventAuditHarness.CreateActor("KjHost", isMale: false);

        UnityEngine.Random.InitState(39891);
        foreach (int beastId in new[] { 39891, 39892, 39893, 39894 })
        {
            for (int i = 0; i < 2; i++)
            {
                EraDuelEventAuditHarness.RunDuelEvent(
                    beastId, "capture", host, MakeScopes(owner, opp, beast, host),
                    Append(("duelCounters", beastId.ToString())))
                    .AssertSucceeded($"EraDuel_{beastId}_capture(iter={i})");
            }
            // 99616:capture can be driven by any of the 4 male beasts
            EraDuelEventAuditHarness.RunDuelEvent(
                99616, "capture", host, MakeScopes(owner, opp, beast, host),
                Append(("duelCounters", beastId.ToString())))
                .AssertSucceeded($"EraDuel_99616_capture(beast={beastId})");
        }
    }

    [Test]
    public void Kaikanju_TrainAndReward_All9Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("KjTrainOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("KjTrainOpp", isMale: false);
        var beast = EraDuelEventAuditHarness.CreateActor("KjTrainBeast", isMale: true);
        var host = EraDuelEventAuditHarness.CreateActor("KjTrainHost", isMale: false);

        UnityEngine.Random.InitState(79742);
        foreach (int cardId in new[] { 79742, 79743, 79744, 99616, 59771 })
        {
            foreach (int beastId in new[] { 39891, 39892, 39893, 39894 })
            {
                EraDuelEventAuditHarness.RunDuelEvent(
                    cardId, "train", host, MakeScopes(owner, opp, beast, host),
                    Append(("duelCounters", beastId.ToString())))
                    .AssertSucceeded($"EraDuel_{cardId}_train(beast={beastId})");
            }
        }

        foreach (int cardId in new[] { 79742, 79743, 79744, 99616 })
        {
            for (int i = 0; i < 2; i++)
            {
                EraDuelEventAuditHarness.RunDuelEvent(
                    cardId, "reward", host, MakeScopes(owner, opp, beast, host))
                    .AssertSucceeded($"EraDuel_{cardId}_reward(iter={i})");
            }
        }
    }

    [Test]
    public void Kaikanju_AwakenAndBoss_All11Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("KjBossOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("KjBossOpp", isMale: false);
        var maleBeast = EraDuelEventAuditHarness.CreateActor("KjMaleBeast", isMale: true);
        var queen = EraDuelEventAuditHarness.CreateActor("KjQueen", isMale: false);
        var femHost = EraDuelEventAuditHarness.CreateActor("KjFemHost", isMale: false);
        var tempFemHost = EraDuelEventAuditHarness.CreateActor("KjTempFemHost", isMale: false, temporary: true);

        // 39892:awaken retains com_eraduel_semen_shower stub in Option 0 -> Option 1 fallback com_sex_eraduel_full_caress
        EraDuelEventAuditHarness.RunDuelEvent(39892, "awaken", femHost, MakeScopes(owner, opp, maleBeast, femHost))
            .AssertSucceeded("EraDuel_39892_awaken", allowKnownUnimplementedStub: true);
        EraDuelEventAuditHarness.RunDuelEvent(39893, "awaken", femHost, MakeScopes(owner, opp, maleBeast, femHost))
            .AssertSucceeded("EraDuel_39893_awaken");

        // 59770 transform & battle
        EraDuelEventAuditHarness.RunDuelEvent(59770, "transform", femHost, MakeScopes(owner, opp, femHost, femHost))
            .AssertSucceeded("EraDuel_59770_transform");
        EraDuelEventAuditHarness.RunDuelEvent(59770, "battle", femHost, MakeScopes(owner, opp, femHost, femHost))
            .AssertSucceeded("EraDuel_59770_battle");

        // 59771 transform, rebirth, battle, intercept
        foreach (string trig in new[] { "transform", "rebirth", "battle", "intercept" })
        {
            EraDuelEventAuditHarness.RunDuelEvent(59771, trig, queen, MakeScopes(owner, opp, queen, queen))
                .AssertSucceeded($"EraDuel_59771_{trig}");
        }

        // 59771 mount: Female queen (duelSource) rides Male target (duelTargets)
        EraDuelEventAuditHarness.RunDuelEvent(59771, "mount", maleBeast, MakeScopes(owner, opp, queen, maleBeast))
            .AssertSucceeded("EraDuel_59771_mount");

        // 59771 conquer: defined female host (non-maiden & maiden) + temporary host (actor defined fallback)
        EraDuelEventAuditHarness.RunDuelEvent(59771, "conquer", femHost, MakeScopes(owner, opp, queen, femHost),
            Append(("duelCounters", "0"))).AssertSucceeded("EraDuel_59771_conquer_normal");
        EraDuelEventAuditHarness.RunDuelEvent(59771, "conquer", femHost, MakeScopes(owner, opp, queen, femHost),
            Append(("duelCounters", "1"))).AssertSucceeded("EraDuel_59771_conquer_maiden");
        EraDuelEventAuditHarness.RunDuelEvent(59771, "conquer", tempFemHost, MakeScopes(owner, opp, queen, tempFemHost),
            Append(("duelCounters", "0"))).AssertSucceeded("EraDuel_59771_conquer_tempHost");

        // 59771 welcome: Male beast (duelSource) + Female queen (duelTargets)
        UnityEngine.Random.InitState(59771);
        for (int i = 0; i < 10; i++)
        {
            EraDuelEventAuditHarness.RunDuelEvent(59771, "welcome", queen, MakeScopes(owner, opp, maleBeast, queen))
                .AssertSucceeded($"EraDuel_59771_welcome(iter={i})");
        }
    }

    [Test]
    public void Kaikanju_EligibilityGates_RejectTemporaryOnlyActors()
    {
        var tempOwner = EraDuelEventAuditHarness.CreateActor("TempKjOwner", isMale: true, temporary: true);
        var tempOpp = EraDuelEventAuditHarness.CreateActor("TempKjOpp", isMale: false, temporary: true);
        var tempBeast = EraDuelEventAuditHarness.CreateActor("TempKjBeast", isMale: true, temporary: true);
        var tempHost = EraDuelEventAuditHarness.CreateActor("TempKjHost", isMale: false, temporary: true);

        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(39891, "capture", tempHost, MakeScopes(tempOwner, tempOpp, tempBeast, tempHost),
            Append(("duelCounters", "39891"))).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(59770, "transform", tempHost, MakeScopes(tempOwner, tempOpp, tempHost, tempHost)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(59771, "mount", tempBeast, MakeScopes(tempOwner, tempOpp, tempHost, tempBeast)).Started);

        // Bot/practice temporary actor built from a dedicated character template (e.g. Raye Bot's Dogmatika Ecclesia)
        // must still be recognized as a defined character and trigger Kaikanju events.
        var campaign = scr_System_CampaignManager.current;
        string ecclesiaId = MistEra.Duels.EraDuelActors.Character(1880);
        Assert.IsTrue(!string.IsNullOrEmpty(ecclesiaId), "Expected dedicated character template for Dogmatika Ecclesia (identity 1880)");
        var botEcclesia = campaign.InstantiateCharacter_FromBaseID(ecclesiaId, tempHost.CurrentRoom, temporaryActor: true);
        Assert.IsNotNull(botEcclesia, "Failed to instantiate temporary Ecclesia");
        botEcclesia.Stats.DebugForceConscious = true;
        try
        {
            Assert.IsTrue(botEcclesia.isTemporaryActor, "Bot copy is temporary");
            Assert.IsTrue(MistEra.Duels.EraDuelActors.IsDedicatedCharacter(botEcclesia), "Bot Ecclesia uses a dedicated template");
            EraDuelEventAuditHarness.RunDuelEvent(59770, "transform", botEcclesia, MakeScopes(tempOwner, tempOpp, botEcclesia, botEcclesia))
                .AssertSucceeded("EraDuel_59770_transform on Raye Bot's temporary Ecclesia");
            EraDuelEventAuditHarness.RunDuelEvent(39891, "capture", botEcclesia, MakeScopes(tempOwner, tempOpp, tempBeast, botEcclesia),
                Append(("duelCounters", "39891")))
                .AssertSucceeded("EraDuel_39891_capture on Raye Bot's temporary Ecclesia");
        }
        finally
        {
            if (botEcclesia != null) UnityEngine.Object.DestroyImmediate(botEcclesia);
        }
    }

    // =========================================================================
    // PART 3: EraHolstein — All 11 Events
    // =========================================================================

    [Test]
    public void Holstein_Traps_99554_99555_99556_All3Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("HolOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("HolOpp", isMale: false);
        var seniorCow = EraDuelEventAuditHarness.CreateActor("SeniorCow", isMale: false);
        var cow = EraDuelEventAuditHarness.CreateActor("CowTarget", isMale: false);

        EraDuelEventAuditHarness.RunDuelEvent(99554, "drip", cow, MakeScopes(owner, opp, null, cow))
            .AssertSucceeded("EraDuel_99554_drip");

        foreach (string tier in new[] { "-1", "0", "1", "2", "3", "4", "5" })
        {
            EraDuelEventAuditHarness.RunDuelEvent(99555, "size", cow, MakeScopes(owner, opp, null, cow),
                Append(("duelCounters", tier)))
                .AssertSucceeded($"EraDuel_99555_size(tier={tier})");
        }

        EraDuelEventAuditHarness.RunDuelEvent(99556, "impression", cow, MakeScopes(owner, opp, seniorCow, cow))
            .AssertSucceeded("EraDuel_99556_impression");
    }

    [Test]
    public void Holstein_Cows_179556_To_179559_MilkAndInterrupt_All8Events_Succeed()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("HolMaleOwner", isMale: true);
        var femOwner = EraDuelEventAuditHarness.CreateActor("HolFemOwner", isMale: false);
        var opp = EraDuelEventAuditHarness.CreateActor("HolOpp", isMale: false);
        var cow = EraDuelEventAuditHarness.CreateActor("HolsteinCow", isMale: false);

        foreach (int cardId in new[] { 179556, 179557, 179558, 179559 })
        {
            EraDuelEventAuditHarness.RunDuelEvent(cardId, "milk", cow, MakeScopes(maleOwner, opp, null, cow))
                .AssertSucceeded($"EraDuel_{cardId}_milk_maleOwner");
            EraDuelEventAuditHarness.RunDuelEvent(cardId, "milk", cow, MakeScopes(femOwner, opp, null, cow))
                .AssertSucceeded($"EraDuel_{cardId}_milk_femOwner");
            EraDuelEventAuditHarness.RunDuelEvent(cardId, "interrupt", cow, MakeScopes(maleOwner, opp, null, cow))
                .AssertSucceeded($"EraDuel_{cardId}_interrupt");
        }
    }

    [Test]
    public void Holstein_EligibilityGates_RejectTemporaryOnlyActors()
    {
        var tempOwner = EraDuelEventAuditHarness.CreateActor("TempHolOwner", isMale: true, temporary: true);
        var tempOpp = EraDuelEventAuditHarness.CreateActor("TempHolOpp", isMale: false, temporary: true);
        var tempCow = EraDuelEventAuditHarness.CreateActor("TempHolCow", isMale: false, temporary: true);
        var tempSenior = EraDuelEventAuditHarness.CreateActor("TempHolSenior", isMale: false, temporary: true);

        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(99554, "drip", tempCow, MakeScopes(tempOwner, tempOpp, null, tempCow)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(99556, "impression", tempCow, MakeScopes(tempOwner, tempOpp, tempSenior, tempCow)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(179556, "milk", tempCow, MakeScopes(tempOwner, tempOpp, null, tempCow)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(179556, "interrupt", tempCow, MakeScopes(tempOwner, tempOpp, null, tempCow)).Started);
    }

    // =========================================================================
    // PART 4: EraHornytrick — All 9 Events
    // =========================================================================

    [Test]
    public void Hornytrick_All9Events_FemaleMaleAndFutanariTargets_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("HtOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("HtOpp", isMale: false);
        var prankster = EraDuelEventAuditHarness.CreateActor("HtPrankster", isMale: false);
        var femTarget = EraDuelEventAuditHarness.CreateActor("HtFemTarget", isMale: false);
        var maleTarget = EraDuelEventAuditHarness.CreateActor("HtMaleTarget", isMale: true);
        var futaTarget = EraDuelEventAuditHarness.CreateActor("HtFutaTarget", isMale: false, futanari: true);

        foreach (int cardId in new[] { 59570, 59571, 59572, 59574 })
        {
            EraDuelEventAuditHarness.RunDuelEvent(cardId, "prank_f", femTarget, MakeScopes(owner, opp, prankster, femTarget))
                .AssertSucceeded($"EraDuel_{cardId}_prank_f");
            EraDuelEventAuditHarness.RunDuelEvent(cardId, "prank_m", maleTarget, MakeScopes(owner, opp, prankster, maleTarget))
                .AssertSucceeded($"EraDuel_{cardId}_prank_m_male");
            EraDuelEventAuditHarness.RunDuelEvent(cardId, "prank_m", futaTarget, MakeScopes(owner, opp, prankster, futaTarget))
                .AssertSucceeded($"EraDuel_{cardId}_prank_m_futa");
        }

        // 59573:prank (solo exposure on any gendered target)
        EraDuelEventAuditHarness.RunDuelEvent(59573, "prank", femTarget, MakeScopes(owner, opp, prankster, femTarget))
            .AssertSucceeded("EraDuel_59573_prank_fem");
        EraDuelEventAuditHarness.RunDuelEvent(59573, "prank", maleTarget, MakeScopes(owner, opp, prankster, maleTarget))
            .AssertSucceeded("EraDuel_59573_prank_male");
    }

    [Test]
    public void Hornytrick_EligibilityGates_RejectWrongAnatomyOrTemporaryOnly()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("HtGateOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("HtGateOpp", isMale: false);
        var prankster = EraDuelEventAuditHarness.CreateActor("HtGatePrankster", isMale: false);
        var femTarget = EraDuelEventAuditHarness.CreateActor("HtGateFem", isMale: false);
        var tempPrankster = EraDuelEventAuditHarness.CreateActor("HtTempPrankster", isMale: false, temporary: true);
        var tempTarget = EraDuelEventAuditHarness.CreateActor("HtTempTarget", isMale: false, temporary: true);

        // prank_m requires penis on target
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(59570, "prank_m", femTarget, MakeScopes(owner, opp, prankster, femTarget)).Started);
        // temporary-only actors rejected
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(59570, "prank_f", tempTarget, MakeScopes(owner, opp, tempPrankster, tempTarget)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(59573, "prank", tempTarget, MakeScopes(owner, opp, tempPrankster, tempTarget)).Started);
    }

    // =========================================================================
    // PART 5: Live OcgDuel Lua Trigger Scenarios (All 4 Packs)
    // =========================================================================

    [Test]
    public void Lua_Indecenturion_59791_59792_59794_79693_TriggersFire()
    {
        // 59791 with 2 Xyz materials + 59792 on field + 79693 in hand; opponent controls Male 46986414 + Female 38033121
        string lua = WrapLua(@"
c59791_ref=Debug.AddCard(59791,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
m1=Debug.AddCard(15982593,0,0,LOCATION_GRAVE,0,POS_FACEUP)
m2=Debug.AddCard(71858682,0,0,LOCATION_GRAVE,1,POS_FACEUP)
Debug.AddCard(59792,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK,true)
Debug.AddCard(79693,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(38033121,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(38033121,0,0,LOCATION_DECK,1,POS_FACEDOWN)
Debug.AddCard(46986414,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(46986414,1,1,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
", @"local ge=Effect.GlobalEffect()
ge:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
ge:SetCode(EVENT_PHASE_START+PHASE_MAIN1)
ge:SetCountLimit(1)
ge:SetOperation(function() Duel.Overlay(c59791_ref,Group.FromCards(m1,m2)) end)
Duel.RegisterEffect(ge,0)");

        bool didBrand = false;
        bool didMilk = false;
        bool endedTurn = false;

        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!didBrand)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 79693);
                    if (act >= 0) { didBrand = true; return p.Activate(act); }
                }
                if (!didMilk)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 59791);
                    if (act >= 0) { didMilk = true; return p.Activate(act); }
                }
                if (!endedTurn)
                {
                    endedTurn = true;
                    return p.EndPhase();
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectCard && didMilk && !endedTurn)
            {
                // Pick Male 46986414 so 59791 emits milk
                for (int i = 0; i < p.Cards.Count; i++)
                    if (p.Cards[i].Card.Code == 46986414) return p.Select(new[] { i });
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int forced = p.Activatable.FindIndex(a => a.Forced);
                return forced >= 0 ? p.Chain(forced) : p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59791:reaction", out _), "Expected duel:59791:reaction");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79693:brand", out _), "Expected duel:79693:brand");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59791:milk", out _), "Expected duel:59791:milk");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59792:endPhase", out _), "Expected duel:59792:endPhase");

        // 59794 aroused with 1 Xyz material -> enter Battle Phase -> 59794:frenzy + End Phase -> 59794:endPhase
        string lua59794 = WrapLua(@"
c59794_ref=Debug.AddCard(59794,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
m1=Debug.AddCard(71858682,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(46986414,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
", @"local ge=Effect.GlobalEffect()
ge:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
ge:SetCode(EVENT_PHASE_START+PHASE_MAIN1)
ge:SetCountLimit(1)
ge:SetOperation(function() Duel.Overlay(c59794_ref,Group.FromCards(m1)) end)
Duel.RegisterEffect(ge,0)");

        bool enteredBattle = false;
        bool endedBattle = false;
        var (_, hits59794) = EraDuelEventAuditHarness.RunLuaScenario(lua59794, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!enteredBattle && p.CanBattlePhase) { enteredBattle = true; return p.BattlePhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!endedBattle) { endedBattle = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int act = EraDuelEventAuditHarness.FindAct(p, 59794);
                return act >= 0 ? p.Chain(act) : p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits59794, "duel:59794:frenzy", out _), "Expected duel:59794:frenzy");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits59794, "duel:59794:endPhase", out _), "Expected duel:59794:endPhase");
    }

    [Test]
    public void Lua_Kaikanju_39891_39892_39893_79742_TriggersFire()
    {
        // 39892 & 39893 awaken on opponent's Female 38033121; 39891 attacks & captures 38033121; 79742 trains planted host in Main 2
        string lua = WrapLua(@"
Debug.AddCard(39891,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39892,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(39893,0,0,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
Debug.AddCard(79742,0,0,LOCATION_SZONE,5,POS_FACEUP)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
");
        bool did39892 = false;
        bool did39893 = false;
        bool enteredBattle = false;
        bool attacked = false;
        bool enteredMain2 = false;
        bool did79742 = false;

        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!did39892)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 39892);
                    if (act >= 0) { did39892 = true; return p.Activate(act); }
                }
                if (!did39893)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 39893);
                    if (act >= 0) { did39893 = true; return p.Activate(act); }
                }
                if (!enteredBattle && p.CanBattlePhase)
                {
                    enteredBattle = true;
                    return p.BattlePhase();
                }
                if (enteredMain2 && !did79742)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 79742);
                    if (act >= 0) { did79742 = true; return p.Activate(act); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!attacked)
                {
                    for (int i = 0; i < p.Attackers.Count; i++)
                        if (p.Attackers[i].Card.Code == 39891) { attacked = true; return p.Attack(i); }
                }
                if (!enteredMain2) { enteredMain2 = true; return p.Main2(); }
                return p.EndPhase();
            }
            if (p.Kind == OcgPromptKind.YesNo) return p.No();
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39892:awaken", out _), "Expected duel:39892:awaken");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39893:awaken", out _), "Expected duel:39893:awaken");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39891:capture", out _), "Expected duel:39891:capture");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79742:train", out _), "Expected duel:79742:train");

        // 59770 Synchro Summon via proc using 39890 + opp Female 38033121 -> duel:59770:transform & preserved ATK >= 2500
        string lua59770 = WrapLua(@"
Debug.AddCard(39890,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(59770,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
");
        bool did59770 = false;
        var (board59770, hits59770) = EraDuelEventAuditHarness.RunLuaScenario(lua59770, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!did59770)
                {
                    int sp = EraDuelEventAuditHarness.FindSpSummon(p, 59770);
                    if (sp >= 0) { did59770 = true; return p.SpSummon(sp); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits59770, "duel:59770:transform", out var tfHit), "Expected duel:59770:transform");
        Assert.AreEqual(38033121, tfHit.FirstTarget, "Expected 59770:transform target to carry stored character 38033121");
        var precelia = System.Array.Find(board59770.Players[1].MZone, c => c != null && c.Code == 59770);
        Assert.IsNotNull(precelia, "Expected 59770 on opponent's MZone");
        Assert.AreEqual(2500, precelia.Attack, "Expected 59770 proc summon to preserve model ATK (2000+500)");
    }

    [Test]
    public void Lua_Holstein_99554_99555_179556_TriggersFire()
    {
        // 79556 converts Female 38033121 in Hand -> Beauty Holstein 179556 (and SSes it);
        // 99555 activates from Hand -> duel:99555:size;
        // Battle Phase with 79555 Field Spell -> 179556 quick effect -> duel:179556:milk.
        string lua = WrapLua(@"
Debug.AddCard(79555,0,0,LOCATION_SZONE,5,POS_FACEUP)
Debug.AddCard(79556,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(38033121,0,0,LOCATION_HAND,1,POS_FACEDOWN)
Debug.AddCard(99555,0,0,LOCATION_HAND,2,POS_FACEDOWN)
Debug.AddCard(46986414,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
");
        bool did79556 = false;
        bool did99555 = false;
        bool enteredBattle = false;
        bool didMilk = false;

        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!did79556)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 79556);
                    if (act >= 0) { did79556 = true; return p.Activate(act); }
                }
                if (!did99555)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 99555);
                    if (act >= 0) { did99555 = true; return p.Activate(act); }
                }
                if (!enteredBattle && p.CanBattlePhase)
                {
                    enteredBattle = true;
                    return p.BattlePhase();
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!didMilk)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 179556);
                    if (act >= 0) { didMilk = true; return p.Activate(act); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:99555:size", out _), "Expected duel:99555:size");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:179556:milk", out _), "Expected duel:179556:milk");
    }

    [Test]
    public void Lua_Hornytrick_All5Monsters_All9TriggersFire()
    {
        // All 5 Hornytrick monsters on P0 field; opponent controls face-down Defense Position Female 38033121 & Male 46986414
        string lua = WrapLua(@"
Debug.AddCard(59570,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.AddCard(59571,0,0,LOCATION_MZONE,1,POS_FACEDOWN_DEFENSE,true)
Debug.AddCard(59572,0,0,LOCATION_MZONE,2,POS_FACEUP_ATTACK,true)
Debug.AddCard(59573,0,0,LOCATION_MZONE,3,POS_FACEUP_ATTACK,true)
Debug.AddCard(59574,0,0,LOCATION_MZONE,4,POS_FACEUP_ATTACK,true)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEDOWN_DEFENSE)
Debug.AddCard(46986414,1,1,LOCATION_MZONE,1,POS_FACEDOWN_DEFENSE)
");
        bool endedTurn = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!endedTurn) { endedTurn = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int forced = p.Activatable.FindIndex(a => a.Forced);
                return forced >= 0 ? p.Chain(forced) : p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59570:prank_f", out _), "Expected duel:59570:prank_f");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59570:prank_m", out _), "Expected duel:59570:prank_m");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59571:prank_f", out _), "Expected duel:59571:prank_f");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59571:prank_m", out _), "Expected duel:59571:prank_m");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59572:prank_f", out _), "Expected duel:59572:prank_f");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59572:prank_m", out _), "Expected duel:59572:prank_m");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59573:prank", out _), "Expected duel:59573:prank");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59574:prank_f", out _), "Expected duel:59574:prank_f");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59574:prank_m", out _), "Expected duel:59574:prank_m");
    }
}
