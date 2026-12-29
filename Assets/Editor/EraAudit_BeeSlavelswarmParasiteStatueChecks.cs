using System;
using System.Collections.Generic;
using System.Linq;
using MistEra.Duels.Ocg;
using NUnit.Framework;

/// <summary>
/// End-to-end EditMode audit tests for:
/// 1) EraSecretBee (17 events)
/// 2) EraSlavelswarm (12 events)
/// 3) EraParasite (10 events)
/// 4) EraSuckingStatue (8 events)
/// Total: 47 events covered via real EventInstance + COM execution (EraDuelEventAuditHarness.RunDuelEvent)
/// plus live OcgDuel Lua scenarios (EraDuelEventAuditHarness.RunLuaScenario) verifying Stage.Notify emission and COM polarity.
/// </summary>
public class EraAudit_BeeSlavelswarmParasiteStatueChecks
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
        int[] females =
        {
            38033121, 39721, 39722, 39723, 39724, 39725, 59720,
            39960, 39961, 39962, 39963, 59565, 59566, 59567, 59568,
            39840, 39841, 39842, 59660, 59661, 59662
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
    // PART 1: EraSecretBee — All 17 Events
    // =========================================================================

    [Test]
    public void SecretBee_All17Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("BeeOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("BeeOpp", isMale: false);
        var target = EraDuelEventAuditHarness.CreateActor("BeeTarget", isMale: false);

        foreach (int cardId in new[] { 39721, 39722, 39723, 39724, 59720 })
        {
            EraDuelEventAuditHarness.RunDuelEvent(cardId, "attack_monster", target, MakeScopes(owner, opp, null, target))
                .AssertSucceeded($"EraDuel_{cardId}_attack_monster");
            EraDuelEventAuditHarness.RunDuelEvent(cardId, "attack_direct", opp, MakeScopes(owner, opp))
                .AssertSucceeded($"EraDuel_{cardId}_attack_direct");
            EraDuelEventAuditHarness.RunDuelEvent(cardId, "endPhase", opp, MakeScopes(owner, opp))
                .AssertSucceeded($"EraDuel_{cardId}_endPhase");
        }

        EraDuelEventAuditHarness.RunDuelEvent(39725, "equip", opp, MakeScopes(owner, opp))
            .AssertSucceeded("EraDuel_39725_equip");
        EraDuelEventAuditHarness.RunDuelEvent(39725, "endPhase", opp, MakeScopes(owner, opp))
            .AssertSucceeded("EraDuel_39725_endPhase");
    }

    [Test]
    public void SecretBee_EligibilityGates_RejectTemporaryActors()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("BeeOwner", isMale: true);
        var tempOpp = EraDuelEventAuditHarness.CreateActor("TempOpp", isMale: false, temporary: true);
        var tempTarget = EraDuelEventAuditHarness.CreateActor("TempTarget", isMale: false, temporary: true);

        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(39721, "attack_monster", tempTarget, MakeScopes(owner, tempOpp, null, tempTarget)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(39721, "attack_direct", tempOpp, MakeScopes(owner, tempOpp)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(39725, "equip", tempOpp, MakeScopes(owner, tempOpp)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(59720, "endPhase", tempOpp, MakeScopes(owner, tempOpp)).Started);
    }

    // =========================================================================
    // PART 2: EraSlavelswarm — All 12 Events
    // =========================================================================

    [Test]
    public void Slavelswarm_Transform_All8Events_Succeed()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("SwarmMaleOwner", isMale: true);
        var maleOpp = EraDuelEventAuditHarness.CreateActor("SwarmMaleOpp", isMale: true);
        var target = EraDuelEventAuditHarness.CreateActor("SwarmTarget", isMale: false);

        foreach (int cardId in new[] { 39960, 39961, 39962, 39963 })
        {
            EraDuelEventAuditHarness.RunDuelEvent(cardId, "transform", target, MakeScopes(maleOwner, maleOpp, null, target))
                .AssertSucceeded($"EraDuel_{cardId}_transform");
            EraDuelEventAuditHarness.RunDuelEvent(cardId, "transform_other", target, MakeScopes(maleOwner, maleOpp, null, target))
                .AssertSucceeded($"EraDuel_{cardId}_transform_other");
        }
    }

    [Test]
    public void Slavelswarm_Capture_All4Events_BothPairAndMistStages_Succeed()
    {
        var master = EraDuelEventAuditHarness.CreateActor("SwarmMaster", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("SwarmOpp", isMale: false);
        var source = EraDuelEventAuditHarness.CreateActor("SwarmBoss", isMale: false);
        var target = EraDuelEventAuditHarness.CreateActor("SwarmVictim", isMale: false);
        var tempSource = EraDuelEventAuditHarness.CreateActor("TempBoss", isMale: false, temporary: true);
        var tempTarget = EraDuelEventAuditHarness.CreateActor("TempVictim", isMale: false, temporary: true);

        foreach (int cardId in new[] { 59565, 59566, 59567, 59568 })
        {
            // Both stages (defined source + defined target + duelMaster for 59567)
            var bothScopes = MakeScopes(master, opp, source, target);
            bothScopes["duelMaster"] = new List<Character_Trainable> { master };
            EraDuelEventAuditHarness.RunDuelEvent(cardId, "capture", target, bothScopes)
                .AssertSucceeded($"EraDuel_{cardId}_capture_both");

            // Pair-only stage (defined source + temporary target -> mist ineligible)
            var pairScopes = MakeScopes(master, opp, source, tempTarget);
            pairScopes["duelMaster"] = new List<Character_Trainable> { master };
            EraDuelEventAuditHarness.RunDuelEvent(cardId, "capture", tempTarget, pairScopes)
                .AssertSucceeded($"EraDuel_{cardId}_capture_pair");

            // Mist-only stage (temporary source missing/null + defined target -> mist only)
            var mistScopes = MakeScopes(master, opp, null, target);
            mistScopes["duelMaster"] = new List<Character_Trainable> { master };
            EraDuelEventAuditHarness.RunDuelEvent(cardId, "capture", target, mistScopes)
                .AssertSucceeded($"EraDuel_{cardId}_capture_mist");

            // Also verify temporary source + defined target still resolves both (defined target qualifies Pair)
            var tempSrcScopes = MakeScopes(master, opp, tempSource, target);
            tempSrcScopes["duelMaster"] = new List<Character_Trainable> { master };
            EraDuelEventAuditHarness.RunDuelEvent(cardId, "capture", target, tempSrcScopes)
                .AssertSucceeded($"EraDuel_{cardId}_capture_tempSource");
        }
    }

    [Test]
    public void Slavelswarm_EligibilityGates_EnforceAnatomyAndDefinedActor()
    {
        var femOwner = EraDuelEventAuditHarness.CreateActor("FemOwner", isMale: false);
        var maleOwner = EraDuelEventAuditHarness.CreateActor("MaleOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var femTarget = EraDuelEventAuditHarness.CreateActor("FemTarget", isMale: false);
        var maleTarget = EraDuelEventAuditHarness.CreateActor("MaleTarget", isMale: true);
        var tempSource = EraDuelEventAuditHarness.CreateActor("TempSrc", isMale: false, temporary: true);
        var tempTarget = EraDuelEventAuditHarness.CreateActor("TempTgt", isMale: false, temporary: true);

        // Female partner has no penis -> rejected
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(39960, "transform", femTarget, MakeScopes(femOwner, opp, null, femTarget)).Started);
        // Male target has no vagina -> rejected for 39962/39963
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(39962, "transform", maleTarget, MakeScopes(maleOwner, opp, null, maleTarget)).Started);
        // Both temporary -> rejected
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(59565, "capture", tempTarget, MakeScopes(maleOwner, opp, tempSource, tempTarget)).Started);
    }

    // =========================================================================
    // PART 3: EraParasite — All 10 Events
    // =========================================================================

    [Test]
    public void Parasite_All10Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("ParOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("ParOpp", isMale: false);
        var host = EraDuelEventAuditHarness.CreateActor("ParHost", isMale: false);

        foreach (int cardId in new[] { 39601, 39602, 39603, 39604, 39605 })
        {
            EraDuelEventAuditHarness.RunDuelEvent(cardId, "equip", host, MakeScopes(owner, opp, null, host))
                .AssertSucceeded($"EraDuel_{cardId}_equip");
            EraDuelEventAuditHarness.RunDuelEvent(cardId, "reaction", host, MakeScopes(owner, opp, null, host))
                .AssertSucceeded($"EraDuel_{cardId}_reaction");
        }
    }

    [Test]
    public void Parasite_EligibilityGates_RejectTemporaryHost()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("ParOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("ParOpp", isMale: false);
        var tempHost = EraDuelEventAuditHarness.CreateActor("TempHost", isMale: false, temporary: true);

        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(39601, "equip", tempHost, MakeScopes(owner, opp, null, tempHost)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(39605, "reaction", tempHost, MakeScopes(owner, opp, null, tempHost)).Started);
    }

    // =========================================================================
    // PART 4: EraSuckingStatue — All 8 Events
    // =========================================================================

    [Test]
    public void SuckingStatue_All8Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("StatueOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("StatueOpp", isMale: false);
        var witch = EraDuelEventAuditHarness.CreateActor("StatueWitch", isMale: false);
        var victim = EraDuelEventAuditHarness.CreateActor("StatueVictim", isMale: false);

        foreach (int cardId in new[] { 59660, 59661 })
        {
            EraDuelEventAuditHarness.RunDuelEvent(cardId, "battle_female", witch, MakeScopes(owner, opp, witch, victim))
                .AssertSucceeded($"EraDuel_{cardId}_battle_female");
            EraDuelEventAuditHarness.RunDuelEvent(cardId, "battle_female_destroyed", witch, MakeScopes(owner, opp, witch))
                .AssertSucceeded($"EraDuel_{cardId}_battle_female_destroyed");
            EraDuelEventAuditHarness.RunDuelEvent(cardId, "battle_other", witch, MakeScopes(owner, opp, witch))
                .AssertSucceeded($"EraDuel_{cardId}_battle_other");
        }

        EraDuelEventAuditHarness.RunDuelEvent(59662, "petrify_win", opp, MakeScopes(owner, opp))
            .AssertSucceeded("EraDuel_59662_petrify_win");
        EraDuelEventAuditHarness.RunDuelEvent(79597, "lure", victim, MakeScopes(owner, opp, witch, victim))
            .AssertSucceeded("EraDuel_79597_lure");
    }

    [Test]
    public void SuckingStatue_EligibilityGates_EnforceAnatomyAndDefinedActor()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("StatueOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("StatueOpp", isMale: false);
        var witch = EraDuelEventAuditHarness.CreateActor("StatueWitch", isMale: false);
        var maleVictim = EraDuelEventAuditHarness.CreateActor("MaleVictim", isMale: true);
        var tempOpp = EraDuelEventAuditHarness.CreateActor("TempOpp", isMale: false, temporary: true);
        var tempWitch = EraDuelEventAuditHarness.CreateActor("TempWitch", isMale: false, temporary: true);
        var tempVictim = EraDuelEventAuditHarness.CreateActor("TempVictim", isMale: false, temporary: true);

        // 59661 battle_female requires victim vagina
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(59661, "battle_female", witch, MakeScopes(owner, opp, witch, maleVictim)).Started);
        // Temporary-only actors rejected
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(59662, "petrify_win", tempOpp, MakeScopes(owner, tempOpp)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(79597, "lure", tempVictim, MakeScopes(owner, opp, tempWitch, tempVictim)).Started);
    }

    // =========================================================================
    // PART 5: Live OcgDuel Lua Trigger Verification
    // =========================================================================

    [Test]
    public void Lua_SecretBee_39721_39725_59720_TriggersFire()
    {
        // Scenario 1: 59720 SZone P1 summons 39725 from face-up Extra -> 39725:equip;
        // 39721 & 59720 attack_monster; End Phase -> 39721:endPhase & 39725:endPhase
        string lua1 = WrapLua(@"
Debug.AddCard(39721,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(59720,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK,true)
Debug.AddCard(39721,0,0,LOCATION_SZONE,0,POS_FACEUP)
Debug.AddCard(59720,0,0,LOCATION_SZONE,1,POS_FACEUP)
Debug.AddCard(39725,0,0,LOCATION_EXTRA,0,POS_FACEUP)
Debug.AddCard(59720,0,0,LOCATION_EXTRA,1,POS_FACEDOWN)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(38033121,1,1,LOCATION_HAND,0,POS_FACEDOWN)
");
        bool activatedP1 = false;
        bool enteredBattle = false;
        bool attacked39721 = false;
        bool attacked59720 = false;
        bool endedTurn = false;

        var (_, hits1) = EraDuelEventAuditHarness.RunLuaScenario(lua1, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!activatedP1)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 59720);
                    if (act >= 0) { activatedP1 = true; return p.Activate(act); }
                }
                if (!enteredBattle && p.CanBattlePhase)
                {
                    enteredBattle = true;
                    return p.BattlePhase();
                }
                if (!endedTurn)
                {
                    endedTurn = true;
                    return p.EndPhase();
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!attacked39721)
                {
                    for (int i = 0; i < p.Attackers.Count; i++)
                        if (p.Attackers[i].Card.Code == 39721) { attacked39721 = true; return p.Attack(i); }
                }
                if (!attacked59720)
                {
                    for (int i = 0; i < p.Attackers.Count; i++)
                        if (p.Attackers[i].Card.Code == 59720) { attacked59720 = true; return p.Attack(i); }
                }
                return p.Main2();
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int i39725 = EraDuelEventAuditHarness.FindAct(p, 39725);
                if (i39725 >= 0) return p.Chain(i39725);
                int i39721 = EraDuelEventAuditHarness.FindAct(p, 39721);
                if (i39721 >= 0) return p.Chain(i39721);
                return p.Activatable.Any(a => a.Forced) ? p.Chain(0) : p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits1, "duel:39725:equip", out _), "Expected duel:39725:equip");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits1, "duel:39721:attack_monster", out _), "Expected duel:39721:attack_monster");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits1, "duel:59720:attack_monster", out _), "Expected duel:59720:attack_monster");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits1, "duel:39721:endPhase", out _), "Expected duel:39721:endPhase");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits1, "duel:39725:endPhase", out _), "Expected duel:39725:endPhase");

        // Scenario 2: 39721 direct attack -> attack_direct
        string lua2 = WrapLua(@"
Debug.AddCard(39721,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
");
        bool bp2 = false;
        bool atk2 = false;
        var (_, hits2) = EraDuelEventAuditHarness.RunLuaScenario(lua2, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!bp2 && p.CanBattlePhase) { bp2 = true; return p.BattlePhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!atk2 && p.Attackers.Count > 0) { atk2 = true; return p.Attack(0); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits2, "duel:39721:attack_direct", out _), "Expected duel:39721:attack_direct");
    }

    [Test]
    public void Lua_Slavelswarm_39962_59565_59567_59568_TriggersFire()
    {
        // 39962 Ritual-transforms into 59567 (emits 39962:transform), then 59565 & 59567 & 59568 capture
        string lua = WrapLua(@"
Debug.AddCard(39962,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39963,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(59567,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(59565,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK,true)
Debug.AddCard(59568,0,0,LOCATION_MZONE,2,POS_FACEUP_ATTACK,true)
Debug.AddCard(39960,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(38033121,0,0,LOCATION_GRAVE,1,POS_FACEUP)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(38033121,1,1,LOCATION_GRAVE,0,POS_FACEUP)
");
        bool did39962 = false;
        bool did59565 = false;
        bool did59567 = false;
        bool did59568 = false;

        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!did39962)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 39962);
                    if (act >= 0) { did39962 = true; return p.Activate(act); }
                }
                if (!did59565)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 59565);
                    if (act >= 0) { did59565 = true; return p.Activate(act); }
                }
                if (!did59567)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 59567);
                    if (act >= 0) { did59567 = true; return p.Activate(act); }
                }
                if (!did59568)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 59568);
                    if (act >= 0) { did59568 = true; return p.Activate(act); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39962:transform", out _), "Expected duel:39962:transform");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59565:capture", out _), "Expected duel:59565:capture");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59567:capture", out _), "Expected duel:59567:capture");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59568:capture", out _), "Expected duel:59568:capture");
    }

    [Test]
    public void Lua_Parasite_39605_EquipAndReaction_TriggersFire()
    {
        // 39605 tributes self, Normal Summons 38033121 from Hand, equips self -> equip, then End Phase -> reaction
        string lua = WrapLua(@"
Debug.AddCard(39605,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(38033121,0,0,LOCATION_HAND,0,POS_FACEDOWN)
");
        bool did39605 = false;
        bool ended = false;

        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!did39605)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 39605);
                    if (act >= 0) { did39605 = true; return p.Activate(act); }
                }
                if (!ended)
                {
                    ended = true;
                    return p.EndPhase();
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39605:equip", out _), "Expected duel:39605:equip");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39605:reaction", out _), "Expected duel:39605:reaction");
    }

    [Test]
    public void Lua_SuckingStatue_59660_59662_79597_TriggersFire()
    {
        // Scenario 1: 79597 (lure) + 59660 attacking lured Female with Malignant Counter -> battle_female
        string lua1 = WrapLua(@"
Debug.AddCard(59660,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.AddCard(79597,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(39840,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(38033121,1,1,LOCATION_DECK,0,POS_FACEDOWN)
", "Duel.RegisterFlagEffect(1, 0x1e0b, 0, 0, 1, 1)");
        bool did79597 = false;
        bool enteredBp = false;
        bool attacked59660 = false;

        var (_, hits1) = EraDuelEventAuditHarness.RunLuaScenario(lua1, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!did79597)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 79597);
                    if (act >= 0) { did79597 = true; return p.Activate(act); }
                }
                if (!enteredBp && p.CanBattlePhase)
                {
                    enteredBp = true;
                    return p.BattlePhase();
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!attacked59660)
                {
                    for (int i = 0; i < p.Attackers.Count; i++)
                        if (p.Attackers[i].Card.Code == 59660) { attacked59660 = true; return p.Attack(i); }
                }
                return p.EndPhase();
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int i59660 = EraDuelEventAuditHarness.FindAct(p, 59660);
                if (i59660 >= 0) return p.Chain(i59660);
                return p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits1, "duel:79597:lure", out _), "Expected duel:79597:lure");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits1, "duel:59660:battle_female", out _), "Expected duel:59660:battle_female");

        // Scenario 2: 59660 attacking Male monster with Malignant Counter -> battle_other
        string lua2 = WrapLua(@"
Debug.AddCard(59660,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.AddCard(46986414,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
", @"
local m=Duel.GetFieldGroup(1,LOCATION_MZONE,0):GetFirst()
if m then m:EnableCounterPermit(0x1e0b,LOCATION_ONFIELD) m:AddCounter(0x1e0b,1) end
");
        bool bp2 = false;
        bool atk2 = false;
        var (_, hits2) = EraDuelEventAuditHarness.RunLuaScenario(lua2, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!bp2 && p.CanBattlePhase) { bp2 = true; return p.BattlePhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!atk2 && p.Attackers.Count > 0) { atk2 = true; return p.Attack(0); }
                return p.EndPhase();
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int i59660 = EraDuelEventAuditHarness.FindAct(p, 59660);
                if (i59660 >= 0) return p.Chain(i59660);
                return p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits2, "duel:59660:battle_other", out _), "Expected duel:59660:battle_other");

        // Scenario 3: 59662 opponent End Phase with 10+ Malignant Counters -> petrify_win
        string lua3 = WrapLua(@"
Debug.AddCard(59662,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.AddCard(46986414,1,1,LOCATION_DECK,0,POS_FACEDOWN)
", "Duel.RegisterFlagEffect(1, 0x1e0b, 0, 0, 1, 10)");
        int idlePasses = 0;
        var (_, hits3) = EraDuelEventAuditHarness.RunLuaScenario(lua3, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (idlePasses++ < 3) return p.EndPhase();
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits3, "duel:59662:petrify_win", out _), "Expected duel:59662:petrify_win");
    }
}
