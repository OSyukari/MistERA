using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using MistEra.Duels.Ocg;
using NUnit.Framework;

/// <summary>
/// End-to-end EditMode audit tests for:
/// - EraClimaxMagic (29 events)
/// - EraPhallicism (20 events)
/// - EraPinzhen (20 events)
/// Total: 69 ERA duel events verified with real Character_Trainable actors and COM execution,
/// plus live OcgDuel Lua scenarios verifying Stage.Notify("duel:&lt;id&gt;:&lt;trigger&gt;", ...) and COM polarity.
/// </summary>
public class EraAudit_ClimaxPhallicismPinzhenChecks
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

    static Dictionary<string, List<string>> WithExtra(params (string k, string v)[] pairs)
    {
        var dict = new Dictionary<string, List<string>>();
        foreach (var (k, v) in pairs)
            dict[k] = new List<string> { v };
        return dict;
    }

    static string WrapLua(string bodyLua, int lp0 = 8000, int lp1 = 8000, int duelist0 = 46986414, int duelist1 = 38033121)
    {
        EraDuelEventAuditHarness.EnsureBooted();
        var sb = new StringBuilder();
        sb.Append("EraGenderTable={");
        int[] females = {
            38033121, 14558127, 36326160,
            39860, 39861, 39862, 39863, 59832, 59833, 59834, 59835, 59836,
            59900, 59901, 59902, 59903, 59909, 59910, 59911
        };
        foreach (int id in females) sb.Append('[').Append(id).Append("]=1,");
        sb.Append("[46986414]=2,[59837]=2,[59904]=2,[159904]=2,");
        sb.Append("}\nEraCardTable={[79810]=true,[79812]=true,[79813]=true,[99630]=true,}\nEraDuelistCode={[0]=").Append(duelist0).Append(",[1]=").Append(duelist1).Append("}\n");
        sb.Append("EraCharacterTable={");
        foreach (int id in OcgLibrary.AllCharacterCardIds()) sb.Append('[').Append(id).Append("]=true,");
        sb.Append("}\nDebug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)\n");
        sb.Append("Debug.SetPlayerInfo(0,").Append(lp0).Append(",0,0)\n");
        sb.Append("Debug.SetPlayerInfo(1,").Append(lp1).Append(",0,0)\n");
        sb.Append(bodyLua);
        sb.Append("\nDebug.ReloadFieldEnd()\n");
        sb.Append("if Era and Era.InstallMaterialEvents then Era.InstallMaterialEvents() end\n");
        return sb.ToString();
    }

    // =========================================================================
    // PART 1: EraClimaxMagic — All 29 Events
    // =========================================================================

    [Test]
    public void ClimaxMagic_PendulumLustMarks_All4_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("CMOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("CMOpp", isMale: false);
        int[] ids = { 39860, 39861, 39862, 39863 };
        foreach (int cardId in ids)
        {
            var girl = EraDuelEventAuditHarness.CreateActor("Girl_" + cardId, isMale: false);
            var r = EraDuelEventAuditHarness.RunDuelEvent(cardId, "lust_mark", owner, MakeScopes(owner, opp, girl, girl));
            r.AssertSucceeded($"EraDuel_{cardId}_lust_mark");
        }
    }

    [Test]
    public void ClimaxMagic_59833_Verre_All4Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("CMOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("CMOpp", isMale: false);
        string[] triggers = { "drain", "drain_mega", "transform", "transform_mega" };
        foreach (string trig in triggers)
        {
            var verre = EraDuelEventAuditHarness.CreateActor("Verre_" + trig, isMale: false);
            var r = EraDuelEventAuditHarness.RunDuelEvent(59833, trig, owner, MakeScopes(owner, opp, verre, verre));
            r.AssertSucceeded($"EraDuel_59833_{trig}");
        }
    }

    [Test]
    public void ClimaxMagic_59834_TriServants_BothEvents_Succeed()
    {
        var ownerMale = EraDuelEventAuditHarness.CreateActor("CMOwnerM", isMale: true);
        var ownerFemale = EraDuelEventAuditHarness.CreateActor("CMOwnerF", isMale: false);
        var opp = EraDuelEventAuditHarness.CreateActor("CMOpp", isMale: false);
        var servants1 = EraDuelEventAuditHarness.CreateActor("Servants1", isMale: false);
        var servants2 = EraDuelEventAuditHarness.CreateActor("Servants2", isMale: false);

        var r1 = EraDuelEventAuditHarness.RunDuelEvent(59834, "heal_oral", ownerMale, MakeScopes(ownerMale, opp, servants1, servants1));
        r1.AssertSucceeded("EraDuel_59834_heal_oral");

        var r2 = EraDuelEventAuditHarness.RunDuelEvent(59834, "heal_caress", ownerFemale, MakeScopes(ownerFemale, opp, servants2, servants2));
        r2.AssertSucceeded("EraDuel_59834_heal_caress");
    }

    [Test]
    public void ClimaxMagic_59835_Sandrion_BothEvents_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("CMOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("CMOpp", isMale: false);
        foreach (string trig in new[] { "extra_attack", "extra_attack_mega" })
        {
            var sandrion = EraDuelEventAuditHarness.CreateActor("Sandrion_" + trig, isMale: false);
            var r = EraDuelEventAuditHarness.RunDuelEvent(59835, trig, owner, MakeScopes(owner, opp, sandrion, sandrion));
            r.AssertSucceeded($"EraDuel_59835_{trig}");
        }
    }

    [Test]
    public void ClimaxMagic_59836_Aruru_Equip_Succeeds()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("CMOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("CMOpp", isMale: false);
        var victim = EraDuelEventAuditHarness.CreateActor("Victim", isMale: false);

        var r = EraDuelEventAuditHarness.RunDuelEvent(59836, "equip", owner, MakeScopes(owner, opp, null, victim));
        r.AssertSucceeded("EraDuel_59836_equip");
    }

    [Test]
    public void ClimaxMagic_59837_And_159837_HaremAndSlave_All4Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("CMOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("CMOpp", isMale: false);
        var victim = EraDuelEventAuditHarness.CreateActor("HaremVictim", isMale: false);

        var r1 = EraDuelEventAuditHarness.RunDuelEvent(59837, "harem_monster", owner, MakeScopes(owner, opp, owner, victim));
        r1.AssertSucceeded("EraDuel_59837_harem_monster");

        var r2 = EraDuelEventAuditHarness.RunDuelEvent(59837, "harem_duelist", owner, MakeScopes(owner, opp, owner));
        r2.AssertSucceeded("EraDuel_59837_harem_duelist");

        foreach (string trig in new[] { "slave_negate", "slave_negate_mega" })
        {
            var slave = EraDuelEventAuditHarness.CreateActor("Slave_" + trig, isMale: false);
            var r = EraDuelEventAuditHarness.RunDuelEvent(159837, trig, owner, MakeScopes(owner, opp, null, slave));
            r.AssertSucceeded($"EraDuel_159837_{trig}");
        }
    }

    [Test]
    public void ClimaxMagic_79810_Laboratory_BothEvents_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("CMOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("CMOpp", isMale: false);
        foreach (string trig in new[] { "tank_absorb", "tank_pulse" })
        {
            var victim = EraDuelEventAuditHarness.CreateActor("TankVictim_" + trig, isMale: false);
            var r = EraDuelEventAuditHarness.RunDuelEvent(79810, trig, owner, MakeScopes(owner, opp, null, victim));
            r.AssertSucceeded($"EraDuel_79810_{trig}");
        }
    }

    [Test]
    public void ClimaxMagic_79812_Boost_BothEvents_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("CMOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("CMOpp", isMale: false);
        var t1 = EraDuelEventAuditHarness.CreateActor("BoostTarget1", isMale: false);
        var t2 = EraDuelEventAuditHarness.CreateActor("BoostTarget2", isMale: false);

        var r1 = EraDuelEventAuditHarness.RunDuelEvent(79812, "boost_sex", owner, MakeScopes(owner, opp, null, t1));
        r1.AssertSucceeded("EraDuel_79812_boost_sex");

        var r2 = EraDuelEventAuditHarness.RunDuelEvent(79812, "boost_mark", owner, MakeScopes(owner, opp, null, t2));
        r2.AssertSucceeded("EraDuel_79812_boost_mark");
    }

    [Test]
    public void ClimaxMagic_79813_DimensionMagic_All6Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("CMOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("CMOpp", isMale: false);
        string[] triggers = {
            "capture_sex", "capture_sex_mega", "capture_mark",
            "harvest_sex", "harvest_sex_mega", "harvest_mark"
        };
        foreach (string trig in triggers)
        {
            var target = EraDuelEventAuditHarness.CreateActor("DimTarget_" + trig, isMale: false);
            var r = EraDuelEventAuditHarness.RunDuelEvent(79813, trig, owner, MakeScopes(owner, opp, null, target));
            r.AssertSucceeded($"EraDuel_79813_{trig}");
        }
    }

    [Test]
    public void ClimaxMagic_99630_Cannon_BothEvents_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("CMOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("CMOpp", isMale: false);
        var victim = EraDuelEventAuditHarness.CreateActor("CannonVictim", isMale: false);

        var r1 = EraDuelEventAuditHarness.RunDuelEvent(99630, "ray_monster", owner, MakeScopes(owner, opp, null, victim));
        r1.AssertSucceeded("EraDuel_99630_ray_monster");

        var r2 = EraDuelEventAuditHarness.RunDuelEvent(99630, "ray_duelist", owner, MakeScopes(owner, opp));
        r2.AssertSucceeded("EraDuel_99630_ray_duelist");
    }

    // =========================================================================
    // PART 2: EraPhallicism — All 20 Events
    // =========================================================================

    [Test]
    public void Phallicism_ServiceMonsters_All7Events_ServiceAndBonusAndBoth_Succeed()
    {
        int[] cards = { 59900, 59901, 59902, 59903, 59909, 59910, 59911 };
        int[] branches = { 10, 11, 13 }; // tier 1 + branch 0 (service), 1 (bonus), 3 (both)
        foreach (int cardId in cards)
        {
            foreach (int rawCounter in branches)
            {
                var owner = EraDuelEventAuditHarness.CreateActor($"PhaOwner_{cardId}_{rawCounter}", isMale: true);
                var opp = EraDuelEventAuditHarness.CreateActor($"PhaOpp_{cardId}_{rawCounter}", isMale: false);
                var r = EraDuelEventAuditHarness.RunDuelEvent(
                    cardId, "service", owner, MakeScopes(owner, opp),
                    extraAppend: WithExtra(("duelCounters", rawCounter.ToString())));
                r.AssertSucceeded($"EraDuel_{cardId}_service(counters={rawCounter})");
            }
        }
    }

    [Test]
    public void Phallicism_59901_SummonFortress_MaleAndFemaleOwner_Succeeds()
    {
        var ownerM = EraDuelEventAuditHarness.CreateActor("PhaOwnerM", isMale: true);
        var ownerF = EraDuelEventAuditHarness.CreateActor("PhaOwnerF", isMale: false);
        var opp = EraDuelEventAuditHarness.CreateActor("PhaOpp", isMale: false);

        var rM = EraDuelEventAuditHarness.RunDuelEvent(59901, "summon_fortress", ownerM, MakeScopes(ownerM, opp));
        rM.AssertSucceeded("EraDuel_59901_summon_fortress(male)");

        var rF = EraDuelEventAuditHarness.RunDuelEvent(59901, "summon_fortress", ownerF, MakeScopes(ownerF, opp));
        rF.AssertSucceeded("EraDuel_59901_summon_fortress(female)");
    }

    [Test]
    public void Phallicism_59904_SacredPhallus_All5Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("PhaOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("PhaOpp", isMale: false);
        var slaveF = EraDuelEventAuditHarness.CreateActor("SlaveF", isMale: false);
        var slaveM = EraDuelEventAuditHarness.CreateActor("SlaveM", isMale: true);

        EraDuelEventAuditHarness.RunDuelEvent(59904, "enslave", owner, MakeScopes(owner, opp, owner, slaveF))
            .AssertSucceeded("EraDuel_59904_enslave(female)");
        EraDuelEventAuditHarness.RunDuelEvent(59904, "enslave", owner, MakeScopes(owner, opp, owner, slaveM))
            .AssertSucceeded("EraDuel_59904_enslave(male)");

        // Run ep_service multiple times to exercise random phaRoll4 branches
        for (int i = 0; i < 6; i++)
        {
            var sf = EraDuelEventAuditHarness.CreateActor("SlaveF_ep_" + i, isMale: false);
            EraDuelEventAuditHarness.RunDuelEvent(59904, "ep_service", owner, MakeScopes(owner, opp, owner, sf))
                .AssertSucceeded($"EraDuel_59904_ep_service(run={i})");
        }

        EraDuelEventAuditHarness.RunDuelEvent(59904, "ep_service_male", owner, MakeScopes(owner, opp, owner, slaveM))
            .AssertSucceeded("EraDuel_59904_ep_service_male");
        EraDuelEventAuditHarness.RunDuelEvent(59904, "ep_damage", owner, MakeScopes(owner, opp, owner))
            .AssertSucceeded("EraDuel_59904_ep_damage");
        EraDuelEventAuditHarness.RunDuelEvent(59904, "awaken", owner, MakeScopes(owner, opp, owner))
            .AssertSucceeded("EraDuel_59904_awaken");
    }

    [Test]
    public void Phallicism_159904_Awakened_All4Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("PhaOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("PhaOpp", isMale: false);
        var slaveF = EraDuelEventAuditHarness.CreateActor("AwakeSlaveF", isMale: false);
        var slaveM = EraDuelEventAuditHarness.CreateActor("AwakeSlaveM", isMale: true);

        EraDuelEventAuditHarness.RunDuelEvent(159904, "enslave", owner, MakeScopes(owner, opp, owner, slaveF))
            .AssertSucceeded("EraDuel_159904_enslave(female)");
        EraDuelEventAuditHarness.RunDuelEvent(159904, "enslave", owner, MakeScopes(owner, opp, owner, slaveM))
            .AssertSucceeded("EraDuel_159904_enslave(male)");

        // Run ep_blessing multiple times to exercise random phaRoll4 branches (cowgirl/missionary/doggy_A/full_assault)
        for (int i = 0; i < 6; i++)
        {
            var sf = EraDuelEventAuditHarness.CreateActor("AwakeSlaveF_ep_" + i, isMale: false);
            EraDuelEventAuditHarness.RunDuelEvent(159904, "ep_blessing", owner, MakeScopes(owner, opp, owner, sf))
                .AssertSucceeded($"EraDuel_159904_ep_blessing(run={i})");
        }

        EraDuelEventAuditHarness.RunDuelEvent(159904, "ep_blessing_male", owner, MakeScopes(owner, opp, owner, slaveM))
            .AssertSucceeded("EraDuel_159904_ep_blessing_male");
        EraDuelEventAuditHarness.RunDuelEvent(159904, "ep_damage", owner, MakeScopes(owner, opp, owner))
            .AssertSucceeded("EraDuel_159904_ep_damage");
    }

    [Test]
    public void Phallicism_Traps_99320_And_99321_All3Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("PhaOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("PhaOpp", isMale: false);
        var targetM = EraDuelEventAuditHarness.CreateActor("BaptismM", isMale: true);

        EraDuelEventAuditHarness.RunDuelEvent(99320, "protect", owner, MakeScopes(owner, opp))
            .AssertSucceeded("EraDuel_99320_protect");

        for (int i = 0; i < 4; i++)
        {
            var targetF = EraDuelEventAuditHarness.CreateActor("BaptismF_" + i, isMale: false);
            EraDuelEventAuditHarness.RunDuelEvent(99321, "baptism", owner, MakeScopes(owner, opp, null, targetF))
                .AssertSucceeded($"EraDuel_99321_baptism(run={i})");
        }

        EraDuelEventAuditHarness.RunDuelEvent(99321, "baptism_male", owner, MakeScopes(owner, opp, null, targetM))
            .AssertSucceeded("EraDuel_99321_baptism_male");
    }

    [Test]
    public void Phallicism_FemaleOwnerFallback_DoesNotStall()
    {
        // Regression test: when owner lacks penis, Phallicism AP branches fall back cleanly via continue option
        var ownerF = EraDuelEventAuditHarness.CreateActor("PhaOwnerF", isMale: false);
        var oppF = EraDuelEventAuditHarness.CreateActor("PhaOppF", isMale: false);
        var r = EraDuelEventAuditHarness.RunDuelEvent(
            59900, "service", ownerF, MakeScopes(ownerF, oppF),
            extraAppend: WithExtra(("duelCounters", "10")));
        r.AssertSucceeded("EraDuel_59900_service(femaleOwnerFallback)");
    }

    // =========================================================================
    // PART 3: EraPinzhen — All 20 Events
    // =========================================================================

    [Test]
    public void Pinzhen_GuMonsters_39726_39727_39728_All4Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("PzOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("PzOpp", isMale: false);

        var v1 = EraDuelEventAuditHarness.CreateActor("PzV1", isMale: false);
        EraDuelEventAuditHarness.RunDuelEvent(39726, "summon", owner, MakeScopes(owner, opp, null, v1))
            .AssertSucceeded("EraDuel_39726_summon");

        var jiangshi = EraDuelEventAuditHarness.CreateActor("PzJiangshi", isMale: false);
        EraDuelEventAuditHarness.RunDuelEvent(39726, "activate", owner, MakeScopes(owner, opp, null, jiangshi))
            .AssertSucceeded("EraDuel_39726_activate");

        var v2 = EraDuelEventAuditHarness.CreateActor("PzV2", isMale: false);
        EraDuelEventAuditHarness.RunDuelEvent(39727, "summon", owner, MakeScopes(owner, opp, null, v2))
            .AssertSucceeded("EraDuel_39727_summon");

        var v3 = EraDuelEventAuditHarness.CreateActor("PzV3", isMale: false);
        EraDuelEventAuditHarness.RunDuelEvent(39728, "summon", owner, MakeScopes(owner, opp, null, v3))
            .AssertSucceeded("EraDuel_39728_summon");
    }

    [Test]
    public void Pinzhen_XyzMonsters_59725_59726_59727_All8Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("PzOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("PzOpp", isMale: false);

        var j1 = EraDuelEventAuditHarness.CreateActor("Jiangshi1", isMale: false);
        EraDuelEventAuditHarness.RunDuelEvent(59725, "summon", owner, MakeScopes(owner, opp, j1, j1))
            .AssertSucceeded("EraDuel_59725_summon");

        var j2 = EraDuelEventAuditHarness.CreateActor("Jiangshi2", isMale: false);
        var v2 = EraDuelEventAuditHarness.CreateActor("Victim2", isMale: false);
        EraDuelEventAuditHarness.RunDuelEvent(59725, "activate", owner, MakeScopes(owner, opp, j2, v2))
            .AssertSucceeded("EraDuel_59725_activate");

        var t1 = EraDuelEventAuditHarness.CreateActor("Talong1", isMale: false);
        EraDuelEventAuditHarness.RunDuelEvent(59726, "summon", owner, MakeScopes(owner, opp, t1, t1))
            .AssertSucceeded("EraDuel_59726_summon");

        var t2 = EraDuelEventAuditHarness.CreateActor("Talong2", isMale: false);
        var v3 = EraDuelEventAuditHarness.CreateActor("Victim3", isMale: false);
        EraDuelEventAuditHarness.RunDuelEvent(59726, "negate", owner, MakeScopes(owner, opp, t2, v3))
            .AssertSucceeded("EraDuel_59726_negate");

        var t3 = EraDuelEventAuditHarness.CreateActor("Talong3", isMale: false);
        EraDuelEventAuditHarness.RunDuelEvent(59726, "activate", owner, MakeScopes(owner, opp, t3, t3))
            .AssertSucceeded("EraDuel_59726_activate");

        var h1 = EraDuelEventAuditHarness.CreateActor("Hanba1", isMale: false);
        EraDuelEventAuditHarness.RunDuelEvent(59727, "summon", owner, MakeScopes(owner, opp, h1, h1))
            .AssertSucceeded("EraDuel_59727_summon");

        var h2 = EraDuelEventAuditHarness.CreateActor("Hanba2", isMale: false);
        var v4 = EraDuelEventAuditHarness.CreateActor("Victim4", isMale: false);
        EraDuelEventAuditHarness.RunDuelEvent(59727, "activate", owner, MakeScopes(owner, opp, h2, v4))
            .AssertSucceeded("EraDuel_59727_activate");

        var h3 = EraDuelEventAuditHarness.CreateActor("Hanba3", isMale: false);
        EraDuelEventAuditHarness.RunDuelEvent(59727, "turnend", owner, MakeScopes(owner, opp, h3, h3))
            .AssertSucceeded("EraDuel_59727_turnend");
    }

    [Test]
    public void Pinzhen_SpellsAndTraps_79746_To_99637_All8Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("PzOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("PzOpp", isMale: false);

        // 79746 turnend (both single target and multi-target group fan-out)
        var g1 = EraDuelEventAuditHarness.CreateActor("LairJ1", isMale: false);
        var g2 = EraDuelEventAuditHarness.CreateActor("LairJ2", isMale: false);
        EraDuelEventAuditHarness.RunDuelEvent(79746, "turnend", owner, MakeScopes(owner, opp, null, g1))
            .AssertSucceeded("EraDuel_79746_turnend(single)");
        EraDuelEventAuditHarness.RunDuelEvent(79746, "turnend", owner, MakeScopes(owner, opp, null, g1, g2))
            .AssertSucceeded("EraDuel_79746_turnend(multi)");

        var vLuling = EraDuelEventAuditHarness.CreateActor("LulingV", isMale: false);
        EraDuelEventAuditHarness.RunDuelEvent(79747, "luling", owner, MakeScopes(owner, opp, null, vLuling))
            .AssertSucceeded("EraDuel_79747_luling");

        var vHerding = EraDuelEventAuditHarness.CreateActor("HerdingJ", isMale: false);
        EraDuelEventAuditHarness.RunDuelEvent(79748, "activate", owner, MakeScopes(owner, opp, null, vHerding))
            .AssertSucceeded("EraDuel_79748_activate");

        var vPot1 = EraDuelEventAuditHarness.CreateActor("PotV1", isMale: false);
        EraDuelEventAuditHarness.RunDuelEvent(99635, "activate", owner, MakeScopes(owner, opp, null, vPot1))
            .AssertSucceeded("EraDuel_99635_activate");

        var vPot2 = EraDuelEventAuditHarness.CreateActor("PotV2", isMale: false);
        EraDuelEventAuditHarness.RunDuelEvent(99635, "trigger", owner, MakeScopes(owner, opp, null, vPot2),
            extraAppend: WithExtra(("duelCounters", "0")))
            .AssertSucceeded("EraDuel_99635_trigger(normal)");
        EraDuelEventAuditHarness.RunDuelEvent(99635, "trigger", owner, MakeScopes(owner, opp, null, vPot2),
            extraAppend: WithExtra(("duelCounters", "1")))
            .AssertSucceeded("EraDuel_99635_trigger(jiangshi)");

        var vPot3 = EraDuelEventAuditHarness.CreateActor("PotV3", isMale: false);
        EraDuelEventAuditHarness.RunDuelEvent(99635, "gaineffect", owner, MakeScopes(owner, opp, null, vPot3))
            .AssertSucceeded("EraDuel_99635_gaineffect");

        EraDuelEventAuditHarness.RunDuelEvent(99636, "negate", owner, MakeScopes(owner, opp))
            .AssertSucceeded("EraDuel_99636_negate");

        var vHarm = EraDuelEventAuditHarness.CreateActor("HarmonyTalong", isMale: false);
        EraDuelEventAuditHarness.RunDuelEvent(99637, "graveactivate", owner, MakeScopes(owner, opp, null, vHarm))
            .AssertSucceeded("EraDuel_99637_graveactivate");
    }

    // =========================================================================
    // PART 4: Live OcgDuel Lua Trigger & Polarity Scenarios
    // =========================================================================

    [Test]
    public void Lua_ClimaxMagic_Boost_LustMark_Lab_Verre_And_Cannon_EmitValidTriggers()
    {
        // Setup: 39860 (Genni) in SZone, 79810 (Lab) in hand, 79812 (Boost) in hand, 59833 (Verre) on field,
        // 59835 (Sandrion) in Extra Deck, 99630 (Cannon) in hand, 38033121 (DMG) in opp GY for Lab banish.
        string lua = WrapLua(@"
local g = Debug.AddCard(39860,0,0,LOCATION_SZONE,0,POS_FACEUP)
Debug.AddCard(59833,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(59835,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(79810,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(79812,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(99630,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(38033121,1,1,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(36326160,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
");
        bool activatedLab = false, activatedBoost = false, activatedCannon = false, activatedVerre = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, step) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!activatedLab)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 79810);
                    if (idx >= 0) { activatedLab = true; return p.Activate(idx); }
                }
                if (!activatedBoost)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 79812);
                    if (idx >= 0) { activatedBoost = true; return p.Activate(idx); }
                }
                if (!activatedCannon)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 99630);
                    if (idx >= 0) { activatedCannon = true; return p.Activate(idx); }
                }
                if (!activatedVerre)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 59833);
                    if (idx >= 0) { activatedVerre = true; return p.Activate(idx); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectCard)
            {
                // Keep 59835 (Sandrion) in Extra Deck for Verre's transform by preferring 38033121 for Lab's banish
                for (int i = 0; i < p.Cards.Count; i++)
                    if (p.Cards[i].Card.Code == 38033121) return p.Select(new[] { i });
                return EraDuelEventAuditHarness.DefaultSelect(p);
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                // Don't prematurely chain Cannon (99630) or Verre (59833) to Boost (79812) before counters are placed
                for (int i = 0; i < p.Activatable.Count; i++)
                    if (p.Activatable[i].Forced) return p.Chain(i);
                return p.Pass();
            }
            if (p.Kind == OcgPromptKind.Option)
            {
                // For 79812 Boost: only mode 2 (add 3 counters) or draw; for 99630 Cannon: mode 1 (ray_monster)
                return p.Choose(0);
            }
            if (p.Kind == OcgPromptKind.YesNo || p.Kind == OcgPromptKind.EffectYesNo)
                return p.Yes();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79810:tank_absorb", out _), "Expected duel:79810:tank_absorb");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79812:boost_sex", out _), "Expected duel:79812:boost_sex");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39860:lust_mark", out _), "Expected duel:39860:lust_mark");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79810:tank_pulse", out _), "Expected duel:79810:tank_pulse");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:99630:ray_monster", out _), "Expected duel:99630:ray_monster");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59833:drain", out _), "Expected duel:59833:drain");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59833:transform", out _), "Expected duel:59833:transform");
    }

    [Test]
    public void Lua_ClimaxMagic_DimensionMagic_CaptureAndHarvest_EmitValidTriggers()
    {
        string lua = WrapLua(@"
Debug.AddCard(79813,0,0,LOCATION_HAND,0,POS_FACEDOWN)
local g = Debug.AddCard(39860,0,0,LOCATION_SZONE,0,POS_FACEUP)
Debug.PreAddCounter(g,0x1,2)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
");
        bool actHand = false, actGy = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, step) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!actHand)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 79813);
                    if (idx >= 0) { actHand = true; return p.Activate(idx); }
                }
                if (!actGy)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 79813);
                    if (idx >= 0) { actGy = true; return p.Activate(idx); }
                }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79813:capture_sex", out _), "Expected duel:79813:capture_sex");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79813:harvest_sex", out _), "Expected duel:79813:harvest_sex");
    }

    [Test]
    public void Lua_Phallicism_Blow_Manua_SacredPhallus_EndPhase_And_Baptism_EmitValidTriggers()
    {
        // Blow places 59904 from EX -> summon_fortress; Manua quick effect -> service;
        // 99321 Baptism enslaves female DMG -> baptism; End Phase -> 59904 ep_service + ep_damage!
        string lua = WrapLua(@"
Debug.AddCard(59901,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(59904,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(59900,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(99321,0,0,LOCATION_SZONE,0,POS_FACEDOWN)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
");
        bool actBlow = false, actManua = false, actBaptism = false, ended = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, step) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!actBlow)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 59901);
                    if (idx >= 0) { actBlow = true; return p.Activate(idx); }
                }
                if (!actBaptism)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 99321);
                    if (idx >= 0) { actBaptism = true; return p.Activate(idx); }
                }
                if (!actManua)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 59900);
                    if (idx >= 0) { actManua = true; return p.Activate(idx); }
                }
                if (!ended) { ended = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.Option)
                return p.Choose(1); // opponent chooses service (branch 0) -> +1 Faith Counter
            if (p.Kind == OcgPromptKind.YesNo || p.Kind == OcgPromptKind.EffectYesNo)
                return p.No(); // skip optional send own card on Baptism
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                for (int i = 0; i < p.Activatable.Count; i++)
                    if (p.Activatable[i].Forced) return p.Chain(i);
                if (ended)
                {
                    int epIdx = EraDuelEventAuditHarness.FindAct(p, 59904);
                    if (epIdx >= 0) return p.Chain(epIdx);
                }
                return p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59901:summon_fortress", out _), "Expected duel:59901:summon_fortress");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59900:service", out _), "Expected duel:59900:service");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:99321:baptism", out _), "Expected duel:99321:baptism");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59904:ep_service", out _), "Expected duel:59904:ep_service");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59904:ep_damage", out _), "Expected duel:59904:ep_damage");
    }

    [Test]
    public void Lua_Phallicism_159904_And_99320_EmitValidTriggers()
    {
        // 159904 on field enslaves female DMG -> enslave; 99320 activates -> protect; End Phase -> ep_blessing + ep_damage
        string lua = WrapLua(@"
Debug.AddCard(159904,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(99320,0,0,LOCATION_SZONE,0,POS_FACEDOWN)
Debug.AddCard(59900,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
");
        bool actAwake = false, actProtect = false, ended = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, step) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!actProtect)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 99320);
                    if (idx >= 0) { actProtect = true; return p.Activate(idx); }
                }
                if (!actAwake)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 159904);
                    if (idx >= 0) { actAwake = true; return p.Activate(idx); }
                }
                if (!ended) { ended = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                for (int i = 0; i < p.Activatable.Count; i++)
                    if (p.Activatable[i].Forced) return p.Chain(i);
                if (ended)
                {
                    int epIdx = EraDuelEventAuditHarness.FindAct(p, 159904);
                    if (epIdx >= 0) return p.Chain(epIdx);
                }
                return p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:159904:enslave", out _), "Expected duel:159904:enslave");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:99320:protect", out _), "Expected duel:99320:protect");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:159904:ep_blessing", out _), "Expected duel:159904:ep_blessing");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:159904:ep_damage", out _), "Expected duel:159904:ep_damage");
    }

    [Test]
    public void Lua_Pinzhen_Gu_Jiangshi_Herding_And_Lair_EmitValidTriggers()
    {
        // 39726 sends female DMG from Deck -> summon; 79748 summons 59725 copying DMG -> activate;
        // 59725 destroys opp female Ki-sikil -> activate; 79746 in FZone (LOCATION_SZONE, 5) -> End Phase turnend!
        string lua = WrapLua(@"
Debug.AddCard(39726,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(38033121,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(79748,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(59725,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(79746,0,0,LOCATION_SZONE,5,POS_FACEUP)
Debug.AddCard(36326160,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
");
        bool actCentipede = false, actHerding = false, actJiangshi = false, ended = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, step) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!actCentipede)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 39726);
                    if (idx >= 0) { actCentipede = true; return p.Activate(idx); }
                }
                if (!actHerding)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 79748);
                    if (idx >= 0) { actHerding = true; return p.Activate(idx); }
                }
                if (!actJiangshi)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 59725);
                    if (idx >= 0) { actJiangshi = true; return p.Activate(idx); }
                }
                if (!ended) { ended = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectCard)
            {
                // When 59725 selects target to destroy, prefer opponent's female Ki-sikil (36326160)
                for (int i = 0; i < p.Cards.Count; i++)
                    if (p.Cards[i].Card.Code == 36326160) return p.Select(new[] { i });
                return EraDuelEventAuditHarness.DefaultSelect(p);
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                // Allow 79746 End Phase trigger; pass everything else
                int lairIdx = EraDuelEventAuditHarness.FindAct(p, 79746);
                return lairIdx >= 0 ? p.Chain(lairIdx) : p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39726:summon", out _), "Expected duel:39726:summon");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79748:activate", out _), "Expected duel:79748:activate");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59725:activate", out _), "Expected duel:59725:activate");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79746:turnend", out _), "Expected duel:79746:turnend");
    }

    [Test]
    public void Lua_Pinzhen_SnakeGu_UrgentEdict_And_Pot_EmitValidTriggers()
    {
        // 39727 destroys own female DMG -> summon; 79747 mode 3 (luling) -> luling; 99635 revives DMG -> activate
        string lua = WrapLua(@"
Debug.AddCard(39727,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(38033121,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(79747,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(36326160,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(36326160,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(36326160,0,0,LOCATION_GRAVE,1,POS_FACEUP)
Debug.AddCard(99635,0,0,LOCATION_SZONE,0,POS_FACEUP)
");
        bool actSnake = false, actEdict = false, actPot = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, step) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!actSnake)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 39727);
                    if (idx >= 0) { actSnake = true; return p.Activate(idx); }
                }
                if (!actEdict)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 79747);
                    if (idx >= 0) { actEdict = true; return p.Activate(idx); }
                }
                if (!actPot)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 99635);
                    if (idx >= 0) { actPot = true; return p.Activate(idx); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            if (p.Kind == OcgPromptKind.Option)
                return p.Choose(p.Values.Count - 1); // choose last available mode (mode 3 luling)
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39727:summon", out _), "Expected duel:39727:summon");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79747:luling", out _), "Expected duel:79747:luling");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:99635:activate", out _), "Expected duel:99635:activate");
    }
}
