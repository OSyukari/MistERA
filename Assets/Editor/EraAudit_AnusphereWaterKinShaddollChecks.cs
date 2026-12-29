using System;
using System.Collections.Generic;
using MistEra.Duels.Ocg;
using NUnit.Framework;

/// <summary>
/// End-to-end EditMode audit tests for EraAnusphere (41 events), EraWaterKin (5 events),
/// and EraShadDOLL (8 events):
/// 1) Runs every single event through EraDuelEvents.TryStartTrigger -> EventManager -> real COM APs.
/// 2) Runs OcgDuel Lua scenarios verifying Stage.Notify("duel:<id>:<trigger>", ...) emission and polarity.
/// </summary>
public class EraAudit_AnusphereWaterKinShaddollChecks
{
    [TearDown]
    public void TearDown()
    {
        EraDuelEventAuditHarness.CleanupActors();
    }

    static Dictionary<string, List<Character_Trainable>> Scopes(
        Character_Trainable owner,
        Character_Trainable opponent,
        Character_Trainable source = null,
        Character_Trainable target = null)
    {
        var s = new Dictionary<string, List<Character_Trainable>>
        {
            ["duelOwner"] = new List<Character_Trainable> { owner },
            ["duelOpponent"] = new List<Character_Trainable> { opponent }
        };
        if (source != null) s["duelSource"] = new List<Character_Trainable> { source };
        if (target != null) s["duelTargets"] = new List<Character_Trainable> { target };
        return s;
    }

    // =========================================================================
    // PART 1: EraAnusphere (41 events)
    // =========================================================================

    [TestCase(39551, "tail_fit")]
    [TestCase(39551, "tail_release")]
    [TestCase(39551, "tail_replace")]
    [TestCase(39552, "tail_fit")]
    [TestCase(39552, "tail_release")]
    [TestCase(39553, "tail_fit")]
    [TestCase(39553, "tail_release")]
    [TestCase(39553, "tail_replace")]
    [TestCase(39553, "tail_level")]
    [TestCase(79551, "battle")]
    [TestCase(79551, "battle_self")]
    [TestCase(199551, "expand")]
    [TestCase(199551, "burst")]
    [TestCase(199551, "attack_expand")]
    [TestCase(199551, "attack_burst")]
    public void Anusphere_TargetSoloEvents_ExecuteCleanly(int cardId, string trigger)
    {
        var owner = EraDuelEventAuditHarness.CreateActor("AnusOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("AnusOpp", isMale: false);
        var target = EraDuelEventAuditHarness.CreateActor("AnusTarget", isMale: false);

        var res = EraDuelEventAuditHarness.RunDuelEvent(
            cardId, trigger, target, Scopes(owner, opp, source: target, target: target));
        res.AssertSucceeded($"EraAnusphere {cardId}:{trigger}");
    }

    [TestCase(79551, "battle_opponent")]
    [TestCase(99550, "wind")]
    [TestCase(99550, "rewrite")]
    [TestCase(99550, "rewrite_repeat")]
    public void Anusphere_OpponentSoloEvents_ExecuteCleanly(int cardId, string trigger)
    {
        var owner = EraDuelEventAuditHarness.CreateActor("AnusOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("AnusOpp", isMale: false);

        var res = EraDuelEventAuditHarness.RunDuelEvent(
            cardId, trigger, opp, Scopes(owner, opp, source: owner, target: opp));
        res.AssertSucceeded($"EraAnusphere {cardId}:{trigger}");
    }

    [TestCase("stage1", false, true)]
    [TestCase("stage1_opponent", true, true)]
    [TestCase("stage2", false, true)]
    [TestCase("stage2_opponent", true, true)]
    [TestCase("stage3", false, false)]
    [TestCase("stage3_opponent", true, false)]
    [TestCase("stage4", false, false)]
    [TestCase("stage4_opponent", true, false)]
    [TestCase("stage5", false, false)]
    [TestCase("stage5_opponent", true, false)]
    [TestCase("stage6", false, false)]
    [TestCase("stage6_opponent", true, false)]
    [TestCase("stage7", false, false)]
    [TestCase("stage7_opponent", true, false)]
    [TestCase("stage8", false, false)]
    [TestCase("stage8_opponent", true, false)]
    [TestCase("stage9", false, true)]
    [TestCase("stage9_opponent", true, true)]
    [TestCase("stage10", false, false)]
    [TestCase("stage10_opponent", true, false)]
    [TestCase("finish", false, false)]
    [TestCase("finish_opponent", true, false)]
    public void Anusphere_59554_AllStages_ExecuteCleanly(string trigger, bool isOpponent, bool hasKnownStub)
    {
        var owner = EraDuelEventAuditHarness.CreateActor("PilicaOwner", isMale: true);
        var pilica = EraDuelEventAuditHarness.CreateActor("PilicaSource", isMale: false);
        var opp = EraDuelEventAuditHarness.CreateActor("PilicaOpp", isMale: false);
        var target = EraDuelEventAuditHarness.CreateActor("PilicaTarget", isMale: false);

        var receiver = isOpponent ? opp : target;
        var res = EraDuelEventAuditHarness.RunDuelEvent(
            59554, trigger, receiver, Scopes(owner, opp, source: pilica, target: target));
        res.AssertSucceeded($"EraAnusphere 59554:{trigger}", allowKnownUnimplementedStub: hasKnownStub);
    }

    // =========================================================================
    // PART 2: EraWaterKin (5 events)
    // =========================================================================

    [TestCase(51961, false)]
    [TestCase(51962, false)]
    [TestCase(51963, false)]
    [TestCase(51964, false)]
    [TestCase(51965, false)]
    [TestCase(51961, true)]
    [TestCase(51965, true)]
    public void WaterKin_EquipEvents_ExecuteCleanly(int cardId, bool futanariOwner)
    {
        var owner = futanariOwner
            ? EraDuelEventAuditHarness.CreateActor("WaterOwnerFuta", isMale: false, futanari: true)
            : EraDuelEventAuditHarness.CreateActor("WaterOwnerMale", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("WaterOpp", isMale: false);
        var mermaid = EraDuelEventAuditHarness.CreateActor("WaterMermaid", isMale: false);

        var res = EraDuelEventAuditHarness.RunDuelEvent(
            cardId, "equip", mermaid, Scopes(owner, opp, source: owner, target: mermaid));
        res.AssertSucceeded($"EraWaterKin {cardId}:equip (futaOwner={futanariOwner})");
    }

    // =========================================================================
    // PART 3: EraShadDOLL (8 events)
    // =========================================================================

    [TestCase("low", "300")]
    [TestCase("medium", "1000")]
    [TestCase("high", "4000")]
    [TestCase("extreme", "9000")]
    public void ShadDOLL_59530_Doll_AllScenes_ExecuteCleanly(string scene, string damage)
    {
        var owner = EraDuelEventAuditHarness.CreateActor("ShadOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("ShadOpp", isMale: false);
        var extra = new Dictionary<string, List<string>>
        {
            ["duelCounters"] = new List<string> { damage },
            ["shadowScene"] = new List<string> { scene }
        };

        var res = EraDuelEventAuditHarness.RunDuelEvent(
            59530, "doll", opp, Scopes(owner, opp, source: owner, target: opp), extraAppend: extra);
        res.AssertSucceeded($"EraShadDOLL 59530:doll ({scene})");
    }

    [Test]
    public void ShadDOLL_59530_Reset_ExecutesCleanly()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("ShadOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("ShadOpp", isMale: false);

        var res = EraDuelEventAuditHarness.RunDuelEvent(
            59530, "reset", opp, Scopes(owner, opp, source: owner, target: opp));
        res.AssertSucceeded("EraShadDOLL 59530:reset");
    }

    [TestCase("low", "1000", 0)]
    [TestCase("medium", "3000", 0)]
    [TestCase("high", "8000", 0)]
    [TestCase("master", "5000", 0)] // Mercy route (option 0) -> runs torture AP
    [TestCase("master", "5000", 1)] // Fight Back route (option 1) -> L569..L587
    public void ShadDOLL_59532_Torment_AllScenesAndChoices_ExecuteCleanly(string scene, string damage, int masterOption)
    {
        var owner = EraDuelEventAuditHarness.CreateActor("ShadOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("ShadOpp", isMale: false);
        var extra = new Dictionary<string, List<string>>
        {
            ["duelCounters"] = new List<string> { damage },
            ["shadowScene"] = new List<string> { scene }
        };

        var res = EraDuelEventAuditHarness.RunDuelEvent(
            59532, "torment", opp, Scopes(owner, opp, source: owner, target: opp),
            extraAppend: extra,
            chooseQuestionOption: (q, ev) =>
            {
                if (q.label == "masterChoice") return masterOption;
                return 0;
            });
        res.AssertSucceeded($"EraShadDOLL 59532:torment ({scene}, opt={masterOption})");
    }

    [TestCase("low", "300")]
    [TestCase("high", "4000")]
    [TestCase("extreme", "9000")]
    public void ShadDOLL_59535_Flame_AllScenes_ExecuteCleanly(string scene, string damage)
    {
        var owner = EraDuelEventAuditHarness.CreateActor("ShadOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("ShadOpp", isMale: false);
        var extra = new Dictionary<string, List<string>>
        {
            ["duelCounters"] = new List<string> { damage },
            ["shadowScene"] = new List<string> { scene }
        };

        var res = EraDuelEventAuditHarness.RunDuelEvent(
            59535, "flame", opp, Scopes(owner, opp, source: owner, target: opp), extraAppend: extra);
        res.AssertSucceeded($"EraShadDOLL 59535:flame ({scene})");
    }

    [Test]
    public void ShadDOLL_59535_Heal_ExecutesCleanly()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("ShadOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("ShadOpp", isMale: false);

        var res = EraDuelEventAuditHarness.RunDuelEvent(
            59535, "heal", opp, Scopes(owner, opp, source: owner, target: opp));
        res.AssertSucceeded("EraShadDOLL 59535:heal");
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ShadDOLL_79530_Pulsate_BothBranches_ExecuteCleanly(bool selfCopy)
    {
        var owner = EraDuelEventAuditHarness.CreateActor("ShadOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("ShadOpp", isMale: false);
        var stolen = selfCopy ? opp : EraDuelEventAuditHarness.CreateActor("ShadStolen", isMale: false);

        var res = EraDuelEventAuditHarness.RunDuelEvent(
            79530, "pulsate", stolen, Scopes(owner, opp, source: owner, target: stolen));
        res.AssertSucceeded($"EraShadDOLL 79530:pulsate (selfCopy={selfCopy})");
    }

    [TestCase(false, false)] // own
    [TestCase(false, true)]  // stolen
    [TestCase(true, false)]  // self
    public void ShadDOLL_79530_SlaveTorment_AllBranches_ExecuteCleanly(bool selfCopy, bool stolen)
    {
        var owner = EraDuelEventAuditHarness.CreateActor("ShadOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("ShadOpp", isMale: false);
        var attacker = selfCopy ? opp : EraDuelEventAuditHarness.CreateActor("ShadSlave", isMale: false);
        var extra = new Dictionary<string, List<string>>
        {
            ["duelCounters"] = new List<string> { "1800" }
        };
        if (stolen) extra["pulsateStolen"] = new List<string> { "1" };

        var res = EraDuelEventAuditHarness.RunDuelEvent(
            79530, "slave_torment", opp, Scopes(owner, opp, source: attacker, target: opp), extraAppend: extra);
        res.AssertSucceeded($"EraShadDOLL 79530:slave_torment (self={selfCopy}, stolen={stolen})");
    }

    [TestCase(true)]  // captive branch (rope + mirror display + counter gain)
    [TestCase(false)] // Meshachrer branch
    public void ShadDOLL_79530_Reaction_BothBranches_ExecuteCleanly(bool captive)
    {
        var owner = EraDuelEventAuditHarness.CreateActor("ShadOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("ShadOpp", isMale: false);
        var target = EraDuelEventAuditHarness.CreateActor("ShadCaptive", isMale: false);
        var extra = new Dictionary<string, List<string>>();
        if (captive)
        {
            extra["pulsateCaptive"] = new List<string> { "1" };
            extra["pulsateMirror"] = new List<string> { "1" };
            extra["pulsateGain"] = new List<string> { "1" };
        }
        else
        {
            extra["pulsateGain"] = new List<string> { "1" };
        }

        var res = EraDuelEventAuditHarness.RunDuelEvent(
            79530, "reaction", target, Scopes(owner, opp, source: owner, target: target), extraAppend: extra);
        res.AssertSucceeded($"EraShadDOLL 79530:reaction (captive={captive})");
    }

    // =========================================================================
    // PART 4: Lua Trigger Verification via OcgDuel
    // =========================================================================

    [TestCase(39551u)]
    [TestCase(39552u)]
    public void Lua_Anusphere_UnionTail_FitAndRelease_FireTriggers(uint tailCode)
    {
        string lua = $@"
EraGenderTable = EraGenderTable or {{}}
EraGenderTable[15951] = ERA_GENDER_FEMALE
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN, 5)
Debug.SetPlayerInfo(0, 8000, 0, 0)
Debug.SetPlayerInfo(1, 8000, 0, 0)
Debug.AddCard({tailCode}, 0, 0, LOCATION_HAND, 0, POS_FACEUP)
Debug.AddCard(15951, 0, 0, LOCATION_MZONE, 0, POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        int phase = 0;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int idx = EraDuelEventAuditHarness.FindAct(p, tailCode);
                if (idx >= 0 && phase < 2)
                {
                    phase++;
                    return p.Activate(idx);
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.YesNo || p.Kind == OcgPromptKind.EffectYesNo)
                return p.No();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, $"duel:{tailCode}:tail_fit", out _), $"Expected duel:{tailCode}:tail_fit");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, $"duel:{tailCode}:tail_release", out _), $"Expected duel:{tailCode}:tail_release");
    }

    [Test]
    public void Lua_Anusphere_39553_FitReleaseAndLevel_FireTriggers()
    {
        string lua = @"
EraGenderTable = EraGenderTable or {}
EraGenderTable[15953] = ERA_GENDER_FEMALE
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN, 5)
Debug.SetPlayerInfo(0, 8000, 0, 0)
Debug.SetPlayerInfo(1, 8000, 0, 0)
Debug.AddCard(39553, 0, 0, LOCATION_HAND, 0, POS_FACEUP)
Debug.AddCard(15953, 1, 1, LOCATION_MZONE, 0, POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        int phase = 0;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int idx = EraDuelEventAuditHarness.FindAct(p, 39553);
                if (idx >= 0 && phase < 2)
                {
                    phase++;
                    return p.Activate(idx);
                }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39553:tail_fit", out _), "Expected duel:39553:tail_fit");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39553:tail_release", out _), "Expected duel:39553:tail_release");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39553:tail_level", out _), "Expected duel:39553:tail_level");
    }

    [Test]
    public void Lua_Anusphere_59554_Stage1_FiresTargetAndOpponentTriggers()
    {
        string lua = @"
EraDuelistCode = {[0]=9990, [1]=15951}
EraGenderTable = EraGenderTable or {}
EraGenderTable[15951] = ERA_GENDER_FEMALE
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN, 5)
Debug.SetPlayerInfo(0, 12000, 0, 0)
Debug.SetPlayerInfo(1, 8000, 0, 0)
Debug.AddCard(59554, 0, 0, LOCATION_MZONE, 0, POS_FACEUP_ATTACK)
Debug.AddCard(39551, 0, 0, LOCATION_GRAVE, 0, POS_FACEUP)
Debug.AddCard(15951, 1, 1, LOCATION_MZONE, 0, POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        bool activated = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!activated)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 59554);
                    if (idx >= 0) { activated = true; return p.Activate(idx); }
                }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        }, eraSource: (key, seat, code) => key == "defined_actor" ? 1 : 0);

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59554:stage1_opponent", out _), "Expected duel:59554:stage1_opponent");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59554:stage1", out _), "Expected duel:59554:stage1");
    }

    [Test]
    public void Lua_Anusphere_79551_DirectAttack_FiresBattleOpponentTrigger()
    {
        string lua = @"
EraDuelistCode = {[0]=9990, [1]=15951}
EraGenderTable = EraGenderTable or {}
EraGenderTable[15951] = ERA_GENDER_FEMALE
EraGenderTable[59555] = ERA_GENDER_FEMALE
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN, 5)
Debug.SetPlayerInfo(0, 8000, 0, 0)
Debug.SetPlayerInfo(1, 8000, 0, 0)
Debug.AddCard(79551, 0, 0, LOCATION_SZONE, 0, POS_FACEUP)
Debug.AddCard(59555, 0, 0, LOCATION_MZONE, 0, POS_FACEUP_ATTACK)
Debug.AddCard(39551, 0, 0, LOCATION_HAND, 0, POS_FACEUP)
Debug.ReloadFieldEnd()
";
        bool equipped = false;
        bool attacked = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!equipped)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 39551);
                    if (idx >= 0) { equipped = true; return p.Activate(idx); }
                }
                if (p.CanBattlePhase && !attacked) return p.BattlePhase();
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!attacked && p.Attackers.Count > 0)
                {
                    attacked = true;
                    return p.Attack(0);
                }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79551:battle_opponent", out _), "Expected duel:79551:battle_opponent");
    }

    [Test]
    public void Lua_Anusphere_99550_Activate_FiresWindTrigger()
    {
        string lua = @"
EraDuelistCode = {[0]=9990, [1]=15951}
EraGenderTable = EraGenderTable or {}
EraGenderTable[15951] = ERA_GENDER_FEMALE
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN, 5)
Debug.SetPlayerInfo(0, 8000, 0, 0)
Debug.SetPlayerInfo(1, 8000, 0, 0)
Debug.AddCard(99550, 0, 0, LOCATION_SZONE, 0, POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        bool activated = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!activated)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 99550);
                    if (idx >= 0) { activated = true; return p.Activate(idx); }
                }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:99550:wind", out _), "Expected duel:99550:wind");
    }

    [Test]
    public void Lua_Anusphere_199551_EquipAndAttack_FiresBurstAndAttackTriggers()
    {
        string lua = @"
EraGenderTable = EraGenderTable or {}
EraGenderTable[15952] = ERA_GENDER_FEMALE
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN, 5)
Debug.SetPlayerInfo(0, 8000, 0, 0)
Debug.SetPlayerInfo(1, 8000, 0, 0)
Debug.AddCard(199551, 0, 0, LOCATION_HAND, 0, POS_FACEUP)
Debug.AddCard(15952, 0, 0, LOCATION_MZONE, 0, POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        bool activated = false;
        bool attacked = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!activated)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 199551);
                    if (idx >= 0) { activated = true; return p.Activate(idx); }
                }
                if (p.CanBattlePhase && !attacked) return p.BattlePhase();
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!attacked && p.Attackers.Count > 0)
                {
                    attacked = true;
                    return p.Attack(0);
                }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:199551:burst", out _), "Expected duel:199551:burst");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:199551:attack_expand", out _), "Expected duel:199551:attack_expand");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:199551:attack_burst", out _), "Expected duel:199551:attack_burst");
    }

    [Test]
    public void Lua_WaterKin_51961_ActivateAndEquip_FiresEquipTrigger()
    {
        string lua = @"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN, 5)
Debug.SetPlayerInfo(0, 8000, 0, 0)
Debug.SetPlayerInfo(1, 8000, 0, 0)
Debug.AddCard(51961, 0, 0, LOCATION_HAND, 0, POS_FACEUP)
Debug.AddCard(15951, 0, 0, LOCATION_DECK, 0, POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        bool activated = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!activated)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 51961);
                    if (idx >= 0) { activated = true; return p.Activate(idx); }
                }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:51961:equip", out _), "Expected duel:51961:equip");
    }

    [TestCase(51962u)]
    [TestCase(51963u)]
    [TestCase(51964u)]
    [TestCase(51965u)]
    public void Lua_WaterKin_EquipFromGY_FiresEquipTrigger(uint gearCode)
    {
        string lua = $@"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN, 5)
Debug.SetPlayerInfo(0, 8000, 0, 0)
Debug.SetPlayerInfo(1, 8000, 0, 0)
Debug.AddCard(15951, 0, 0, LOCATION_MZONE, 0, POS_FACEUP_ATTACK)
Debug.AddCard({gearCode}, 0, 0, LOCATION_GRAVE, 0, POS_FACEUP)
Debug.ReloadFieldEnd()
";
        bool activated = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!activated)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 15951);
                    if (idx >= 0) { activated = true; return p.Activate(idx); }
                }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, $"duel:{gearCode}:equip", out _), $"Expected duel:{gearCode}:equip");
    }

    [Test]
    public void Lua_ShadDOLL_59530_DollAndReset_FireTriggers()
    {
        string lua = @"
EraDuelistCode = {[0]=9990, [1]=15951}
EraGenderTable = EraGenderTable or {}
EraGenderTable[15951] = ERA_GENDER_FEMALE
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN, 5)
Debug.SetPlayerInfo(0, 8000, 0, 0)
Debug.SetPlayerInfo(1, 8000, 0, 0)
Debug.AddCard(59530, 0, 0, LOCATION_MZONE, 0, POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        bool attacked = false;
        bool reset = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!attacked && p.CanBattlePhase) return p.BattlePhase();
                if (attacked && !reset)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 59530);
                    if (idx >= 0) { reset = true; return p.Activate(idx); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!attacked && p.Attackers.Count > 0)
                {
                    attacked = true;
                    return p.Attack(0);
                }
                if (p.CanMain2) return p.Main2();
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59530:doll", out _), "Expected duel:59530:doll");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59530:reset", out _), "Expected duel:59530:reset");
    }

    [Test]
    public void Lua_ShadDOLL_59532_Torment_FiresTrigger()
    {
        string lua = @"
EraDuelistCode = {[0]=9990, [1]=15951}
EraGenderTable = EraGenderTable or {}
EraGenderTable[15951] = ERA_GENDER_FEMALE
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN, 5)
Debug.SetPlayerInfo(0, 8000, 0, 0)
Debug.SetPlayerInfo(1, 8000, 0, 0)
Debug.AddCard(59532, 0, 0, LOCATION_MZONE, 0, POS_FACEUP_ATTACK)
Debug.AddCard(59530, 0, 0, LOCATION_GRAVE, 0, POS_FACEUP)
Debug.ReloadFieldEnd()
";
        bool attacked = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!attacked && p.CanBattlePhase) return p.BattlePhase();
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!attacked && p.Attackers.Count > 0)
                {
                    attacked = true;
                    return p.Attack(0);
                }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59532:torment", out _), "Expected duel:59532:torment");
    }

    [Test]
    public void Lua_ShadDOLL_59535_FlameAndHeal_FireTriggers()
    {
        string lua = @"
EraDuelistCode = {[0]=9990, [1]=15951}
EraGenderTable = EraGenderTable or {}
EraGenderTable[15951] = ERA_GENDER_FEMALE
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN, 5)
Debug.SetPlayerInfo(0, 8000, 0, 0)
Debug.SetPlayerInfo(1, 8000, 0, 0)
Debug.AddCard(59535, 0, 0, LOCATION_MZONE, 0, POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        bool attacked = false;
        bool healed = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!attacked && p.CanBattlePhase) return p.BattlePhase();
                if (attacked && !healed)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 59535);
                    if (idx >= 0) { healed = true; return p.Activate(idx); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!attacked && p.Attackers.Count > 0)
                {
                    attacked = true;
                    return p.Attack(0);
                }
                if (p.CanMain2) return p.Main2();
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59535:flame", out _), "Expected duel:59535:flame");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59535:heal", out _), "Expected duel:59535:heal");
    }

    [Test]
    public void Lua_ShadDOLL_79530_PulsateSlaveTormentAndReaction_FireTriggers()
    {
        string lua = @"
EraDuelistCode = {[0]=9990, [1]=15951}
EraGenderTable = EraGenderTable or {}
EraGenderTable[15951] = ERA_GENDER_FEMALE
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN, 5)
Debug.SetPlayerInfo(0, 8000, 0, 0)
Debug.SetPlayerInfo(1, 8000, 0, 0)
local f = Debug.AddCard(79530, 0, 0, LOCATION_SZONE, 5, POS_FACEUP)
Debug.PreAddCounter(f, 0x1e05, 3)
Debug.AddCard(15951, 0, 0, LOCATION_MZONE, 0, POS_FACEUP_ATTACK)
Debug.AddCard(15952, 1, 1, LOCATION_GRAVE, 0, POS_FACEUP)
Debug.AddCard(15953, 1, 1, LOCATION_DECK, 0, POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        bool pulsed = false;
        bool attacked = false;
        bool ended = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!pulsed)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 79530);
                    if (idx >= 0) { pulsed = true; return p.Activate(idx); }
                }
                if (!attacked && p.CanBattlePhase) return p.BattlePhase();
                if (!ended) { ended = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!attacked && p.Attackers.Count > 0)
                {
                    attacked = true;
                    return p.Attack(0);
                }
                if (p.CanMain2) return p.Main2();
                return p.EndPhase();
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79530:pulsate", out _), "Expected duel:79530:pulsate");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79530:slave_torment", out _), "Expected duel:79530:slave_torment");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79530:reaction", out _), "Expected duel:79530:reaction");
    }
}
