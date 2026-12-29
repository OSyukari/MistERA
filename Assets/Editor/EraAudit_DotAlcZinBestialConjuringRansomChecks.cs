using System;
using System.Collections.Generic;
using System.Linq;
using MistEra.Duels.Ocg;
using NUnit.Framework;

/// <summary>
/// End-to-end EditMode audit tests for 5 ERA duel event packs (53 events total):
///   1. EraDotAlc (17 events)
///   2. EraDotZin (15 events)
///   3. EraBestialLust (17 events)
///   4. EraConjuring (2 events)
///   5. EraERANSOM (2 events)
/// Covers:
///   - Real EventInstance + COM AP execution via EraDuelEventAuditHarness.RunDuelEvent(...)
///     across every event, branch, gender, fallback, and eligibility gate.
///   - Live OcgDuel Lua trigger scenarios via EraDuelEventAuditHarness.RunLuaScenario(...)
///     verifying Stage.Notify("duel:&lt;id&gt;:&lt;trigger&gt;", ...) emission and COM polarity.
/// </summary>
public class EraAudit_DotAlcZinBestialConjuringRansomChecks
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
            38033121, 1669, 39820, 39821, 39822, 39824,
            59870, 59871, 59872, 59873
        };
        int[] males = {
            46986414, 39940, 39941, 39942, 39943, 39944, 59940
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
    // PART 1: EraDotAlc — All 17 Events
    // =========================================================================

    [Test]
    public void DotAlc_Monsters_All4Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("AlcOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("AlcOpp", isMale: false);
        var target = EraDuelEventAuditHarness.CreateActor("AlcTarget", isMale: false);

        foreach (var (cardId, trig) in new[]
        {
            (59870, "equip"),
            (59871, "glass_dress"),
            (59872, "equip"),
            (59873, "equip"),
        })
        {
            EraDuelEventAuditHarness.RunDuelEvent(cardId, trig, target, MakeScopes(owner, opp, null, target),
                Append(("duelCounters", "150")))
                .AssertSucceeded($"EraDuel_{cardId}_{trig}");
        }
    }

    [Test]
    public void DotAlc_EquipSpells_All11Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("AlcOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("AlcOpp", isMale: false);
        var femTarget = EraDuelEventAuditHarness.CreateActor("AlcFem", isMale: false);
        var maleTarget = EraDuelEventAuditHarness.CreateActor("AlcMale", isMale: true);

        foreach (var (cardId, trig, counters) in new[]
        {
            (79921, "equip_affinity", "50"),
            (79921, "equip", "150"),
            (79921, "serve", "150"),
            (79922, "equip_affinity", "50"),
            (79922, "equip", "150"),
            (79922, "arouse", "150"),
            (79922, "milk", "150"),
            (79923, "equip_affinity", "50"),
            (79923, "equip", "150"),
            (79924, "equip_affinity", "50"),
            (79924, "equip", "150"),
        })
        {
            EraDuelEventAuditHarness.RunDuelEvent(cardId, trig, femTarget, MakeScopes(owner, opp, null, femTarget),
                Append(("duelCounters", counters)))
                .AssertSucceeded($"EraDuel_{cardId}_{trig}");
        }

        // 79922_arouse can also target a face-up Male monster (skips breast_self cleanly via continue)
        EraDuelEventAuditHarness.RunDuelEvent(79922, "arouse", maleTarget, MakeScopes(owner, opp, null, maleTarget),
            Append(("duelCounters", "150")))
            .AssertSucceeded("EraDuel_79922_arouse_male");
    }

    [Test]
    public void DotAlc_LiveChangeAndShoot_All2Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("AlcOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("AlcOpp", isMale: false);
        var target = EraDuelEventAuditHarness.CreateActor("AlcTarget", isMale: false);

        // 79926_live_change: all 3 countdown branches (0, 1, 2)
        foreach (string roll in new[] { "0", "1", "2" })
        {
            EraDuelEventAuditHarness.RunDuelEvent(79926, "live_change", target, MakeScopes(owner, opp, null, target),
                Append(("duelCounters", roll)))
                .AssertSucceeded($"EraDuel_79926_live_change(roll={roll})");
        }

        // 79927_shoot
        EraDuelEventAuditHarness.RunDuelEvent(79927, "shoot", target, MakeScopes(owner, opp, null, target),
            Append(("duelCounters", "300")))
            .AssertSucceeded("EraDuel_79927_shoot");
    }

    [Test]
    public void DotAlc_EligibilityGates_RejectTemporaryOnlyActors()
    {
        var tempOwner = EraDuelEventAuditHarness.CreateActor("TempOwner", isMale: true, temporary: true);
        var tempOpp = EraDuelEventAuditHarness.CreateActor("TempOpp", isMale: false, temporary: true);
        var tempTarget = EraDuelEventAuditHarness.CreateActor("TempTarget", isMale: false, temporary: true);

        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(59870, "equip", tempTarget, MakeScopes(tempOwner, tempOpp, null, tempTarget)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(79921, "serve", tempTarget, MakeScopes(tempOwner, tempOpp, null, tempTarget)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(79926, "live_change", tempTarget, MakeScopes(tempOwner, tempOpp, null, tempTarget), Append(("duelCounters", "1"))).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(79927, "shoot", tempTarget, MakeScopes(tempOwner, tempOpp, null, tempTarget)).Started);
    }

    // =========================================================================
    // PART 2: EraDotZin — All 15 Events
    // =========================================================================

    [Test]
    public void DotZin_StealExposeExSoften_All8Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("ZinOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("ZinOpp", isMale: false);
        var zinCard = EraDuelEventAuditHarness.CreateActor("ZinMonster", isMale: false);
        var victim = EraDuelEventAuditHarness.CreateActor("ZinVictim", isMale: false);

        foreach (var (cardId, trig, src, tgt) in new[]
        {
            (39820, "zin_steal", victim, victim),
            (39820, "zin_expose", zinCard, zinCard),
            (39821, "zin_steal", victim, victim),
            (39821, "zin_expose", zinCard, zinCard),
            (39822, "zin_expose", zinCard, zinCard),
            (39822, "zin_ex_summon", zinCard, victim),
            (39824, "zin_expose", zinCard, zinCard),
            (39824, "zin_soften", zinCard, victim),
        })
        {
            EraDuelEventAuditHarness.RunDuelEvent(cardId, trig, tgt, MakeScopes(owner, opp, src, tgt))
                .AssertSucceeded($"EraDuel_{cardId}_{trig}");
        }

        // 39824_zin_soften also supports targeting herself (solo COM)
        EraDuelEventAuditHarness.RunDuelEvent(39824, "zin_soften", zinCard, MakeScopes(owner, opp, zinCard, zinCard))
            .AssertSucceeded("EraDuel_39824_zin_soften_self");
    }

    [Test]
    public void DotZin_BattleActs_All7Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("ZinOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("ZinOpp", isMale: false);
        var zinGirl = EraDuelEventAuditHarness.CreateActor("ZinGirl", isMale: false);
        var femPartner = EraDuelEventAuditHarness.CreateActor("FemPartner", isMale: false);
        var malePartner = EraDuelEventAuditHarness.CreateActor("MalePartner", isMale: true);
        var futaPartner = EraDuelEventAuditHarness.CreateActor("FutaPartner", isMale: false, futanari: true);

        // Solo battle acts (Tentacle, Slime, Goblin)
        foreach (string trig in new[] { "zin_act_tentacle", "zin_act_slime", "zin_act_goblin" })
        {
            EraDuelEventAuditHarness.RunDuelEvent(39820, trig, zinGirl, MakeScopes(owner, opp, zinGirl, zinGirl))
                .AssertSucceeded($"EraDuel_39820_{trig}");
        }

        // Paired battle acts (Female, Male, Futanari)
        EraDuelEventAuditHarness.RunDuelEvent(39820, "zin_act_female", zinGirl, MakeScopes(owner, opp, femPartner, zinGirl))
            .AssertSucceeded("EraDuel_39820_zin_act_female");
        EraDuelEventAuditHarness.RunDuelEvent(39820, "zin_act_male", zinGirl, MakeScopes(owner, opp, malePartner, zinGirl))
            .AssertSucceeded("EraDuel_39820_zin_act_male");
        EraDuelEventAuditHarness.RunDuelEvent(39820, "zin_act_futanari", zinGirl, MakeScopes(owner, opp, futaPartner, zinGirl))
            .AssertSucceeded("EraDuel_39820_zin_act_futanari");

        // Genderless battle act: both with empty duelSource (typical genderless E.R.A monster) and with an actor
        EraDuelEventAuditHarness.RunDuelEvent(39820, "zin_act_other", zinGirl, MakeScopes(owner, opp, null, zinGirl))
            .AssertSucceeded("EraDuel_39820_zin_act_other_emptySource");
        EraDuelEventAuditHarness.RunDuelEvent(39820, "zin_act_other", zinGirl, MakeScopes(owner, opp, malePartner, zinGirl))
            .AssertSucceeded("EraDuel_39820_zin_act_other_withSource");
    }

    [Test]
    public void DotZin_EligibilityGates_RejectInvalidActors()
    {
        var tempOwner = EraDuelEventAuditHarness.CreateActor("TempOwner", isMale: true, temporary: true);
        var tempOpp = EraDuelEventAuditHarness.CreateActor("TempOpp", isMale: false, temporary: true);
        var tempGirl = EraDuelEventAuditHarness.CreateActor("TempGirl", isMale: false, temporary: true);
        var tempMale = EraDuelEventAuditHarness.CreateActor("TempMale", isMale: true, temporary: true);
        var defGirl = EraDuelEventAuditHarness.CreateActor("DefGirl", isMale: false);
        var defFem = EraDuelEventAuditHarness.CreateActor("DefFem", isMale: false);

        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(39820, "zin_expose", tempGirl, MakeScopes(tempOwner, tempOpp, tempGirl, tempGirl)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(39820, "zin_act_male", tempGirl, MakeScopes(tempOwner, tempOpp, tempMale, tempGirl)).Started);
        // zin_act_male requires penis on duelSource
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(39820, "zin_act_male", defGirl, MakeScopes(tempOwner, tempOpp, defFem, defGirl)).Started);
    }

    // =========================================================================
    // PART 3: EraBestialLust — All 17 Events
    // =========================================================================

    [Test]
    public void BestialLust_MainDeckBeasts_All10Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("BLOwner", isMale: true);
        var oppFem = EraDuelEventAuditHarness.CreateActor("BLOppFem", isMale: false);
        var beast = EraDuelEventAuditHarness.CreateActor("BLBeast", isMale: true);
        var victim = EraDuelEventAuditHarness.CreateActor("BLVictim", isMale: false);

        foreach (int cardId in new[] { 39940, 39941, 39942, 39943, 39944 })
        {
            EraDuelEventAuditHarness.RunDuelEvent(cardId, "capture", victim, MakeScopes(owner, oppFem, beast, victim))
                .AssertSucceeded($"EraDuel_{cardId}_capture");
            EraDuelEventAuditHarness.RunDuelEvent(cardId, "direct_attack", oppFem, MakeScopes(owner, oppFem, beast))
                .AssertSucceeded($"EraDuel_{cardId}_direct_attack");
        }
    }

    [Test]
    public void BestialLust_KingAndSpells_All7Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("BLOwner", isMale: true);
        var oppFem = EraDuelEventAuditHarness.CreateActor("BLOppFem", isMale: false);
        var king = EraDuelEventAuditHarness.CreateActor("BLKing", isMale: true);
        var broodmare = EraDuelEventAuditHarness.CreateActor("BLBroodmare", isMale: false);
        var maleTarget = EraDuelEventAuditHarness.CreateActor("BLMaleTarget", isMale: true);

        // 59940_birth: primary path (Female -> pseudo_contraction + pseudo_birth) and fallback path (Male -> full_caress)
        EraDuelEventAuditHarness.RunDuelEvent(59940, "birth", broodmare, MakeScopes(owner, oppFem, king, broodmare))
            .AssertSucceeded("EraDuel_59940_birth_female");
        EraDuelEventAuditHarness.RunDuelEvent(59940, "birth", maleTarget, MakeScopes(owner, oppFem, king, maleTarget))
            .AssertSucceeded("EraDuel_59940_birth_maleFallback");

        // 59940_capture & direct_attack
        EraDuelEventAuditHarness.RunDuelEvent(59940, "capture", broodmare, MakeScopes(owner, oppFem, king, broodmare))
            .AssertSucceeded("EraDuel_59940_capture");
        EraDuelEventAuditHarness.RunDuelEvent(59940, "direct_attack", oppFem, MakeScopes(owner, oppFem, king))
            .AssertSucceeded("EraDuel_59940_direct_attack");

        // 79950 reactions & 79953 capture
        foreach (var (cardId, trig) in new[]
        {
            (79950, "reaction_king"),
            (79950, "reaction_pack"),
            (79950, "reaction_pack_more"),
            (79953, "capture"),
        })
        {
            EraDuelEventAuditHarness.RunDuelEvent(cardId, trig, broodmare, MakeScopes(owner, oppFem, king, broodmare))
                .AssertSucceeded($"EraDuel_{cardId}_{trig}");
        }
    }

    [Test]
    public void BestialLust_EligibilityGates_RejectInvalidActors()
    {
        var tempOwner = EraDuelEventAuditHarness.CreateActor("TempOwner", isMale: true, temporary: true);
        var tempOpp = EraDuelEventAuditHarness.CreateActor("TempOpp", isMale: false, temporary: true);
        var tempBeast = EraDuelEventAuditHarness.CreateActor("TempBeast", isMale: true, temporary: true);
        var tempVictim = EraDuelEventAuditHarness.CreateActor("TempVictim", isMale: false, temporary: true);
        var defMale = EraDuelEventAuditHarness.CreateActor("DefMale", isMale: true);
        var defFem = EraDuelEventAuditHarness.CreateActor("DefFem", isMale: false);

        // Temp-only pair rejected
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(39940, "capture", tempVictim, MakeScopes(tempOwner, tempOpp, tempBeast, tempVictim)).Started);
        // Male receiver has no vagina -> rejected
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(39940, "capture", defMale, MakeScopes(tempOwner, tempOpp, defMale, defMale)).Started);
        // Female doer has no penis -> rejected
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(39940, "capture", defFem, MakeScopes(tempOwner, tempOpp, defFem, defFem)).Started);
        // Temp-only birth rejected
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(59940, "birth", tempVictim, MakeScopes(tempOwner, tempOpp, tempBeast, tempVictim)).Started);
    }

    // =========================================================================
    // PART 4: EraConjuring — All 2 Events
    // =========================================================================

    [Test]
    public void Conjuring_CrossAndScales_All2Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("ConjOwner", isMale: false);
        var opp = EraDuelEventAuditHarness.CreateActor("ConjOpp", isMale: true);
        var femTarget = EraDuelEventAuditHarness.CreateActor("ConjFem", isMale: false);
        var maleTarget = EraDuelEventAuditHarness.CreateActor("ConjMale", isMale: true);
        var tempTarget = EraDuelEventAuditHarness.CreateActor("ConjTemp", isMale: false, temporary: true);

        foreach (var (cardId, trig, counters) in new[]
        {
            (99580, "cross", "150"),
            (99581, "scales", "300"),
        })
        {
            EraDuelEventAuditHarness.RunDuelEvent(cardId, trig, femTarget, MakeScopes(owner, opp, null, femTarget),
                Append(("duelCounters", counters)))
                .AssertSucceeded($"EraDuel_{cardId}_{trig}_fem");
            EraDuelEventAuditHarness.RunDuelEvent(cardId, trig, maleTarget, MakeScopes(owner, opp, null, maleTarget),
                Append(("duelCounters", counters)))
                .AssertSucceeded($"EraDuel_{cardId}_{trig}_male");
            Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(cardId, trig, tempTarget, MakeScopes(owner, opp, null, tempTarget)).Started);
        }
    }

    // =========================================================================
    // PART 5: EraERANSOM — All 2 Events
    // =========================================================================

    [Test]
    public void ERANSOM_PublishAndBanishPublish_All2Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("RansomOwner", isMale: true);
        var oppFem = EraDuelEventAuditHarness.CreateActor("RansomOppFem", isMale: false);
        var oppMale = EraDuelEventAuditHarness.CreateActor("RansomOppMale", isMale: true);
        var tempOpp = EraDuelEventAuditHarness.CreateActor("RansomTempOpp", isMale: false, temporary: true);

        foreach (string trig in new[] { "publish", "banish_publish" })
        {
            EraDuelEventAuditHarness.RunDuelEvent(179717, trig, oppFem, MakeScopes(owner, oppFem))
                .AssertSucceeded($"EraDuel_179717_{trig}_fem");
            EraDuelEventAuditHarness.RunDuelEvent(179717, trig, oppMale, MakeScopes(owner, oppMale))
                .AssertSucceeded($"EraDuel_179717_{trig}_male");
            Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(179717, trig, tempOpp, MakeScopes(owner, tempOpp)).Started);
        }
    }

    // =========================================================================
    // PART 6: Live OcgDuel Lua Trigger Verification
    // =========================================================================

    [Test]
    public void Lua_DotAlc_59871_59873_79921_79927_TriggersFire()
    {
        string lua = WrapLua(@"
Debug.AddCard(59871,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.AddCard(59873,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK,true)
Debug.AddCard(38033121,0,0,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
Debug.AddCard(79921,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(79927,0,0,LOCATION_HAND,1,POS_FACEDOWN)
Debug.AddCard(79922,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(79924,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
");
        bool did59871 = false, did59873 = false, did79921 = false, did79927 = false, enteredBattle = false;

        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!did59871)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 59871);
                    if (act >= 0) { did59871 = true; return p.Activate(act); }
                }
                if (!did59873)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 59873);
                    if (act >= 0) { did59873 = true; return p.Activate(act); }
                }
                if (!did79927)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 79927);
                    if (act >= 0) { did79927 = true; return p.Activate(act); }
                }
                if (!did79921)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 79921);
                    if (act >= 0) { did79921 = true; return p.Activate(act); }
                }
                if (!enteredBattle && p.CanBattlePhase)
                {
                    enteredBattle = true;
                    return p.BattlePhase();
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
                return null;
            if (p.Kind == OcgPromptKind.SelectCard)
            {
                // When equipping 79921, target opponent's 38033121 so Battle Phase start triggers 79921:serve
                if (did79921 && !enteredBattle)
                {
                    for (int i = 0; i < p.Cards.Count; i++)
                        if (p.Cards[i].Card.Controller == 1 && p.Cards[i].Card.Code == 38033121)
                            return p.Select(new[] { i });
                }
                return EraDuelEventAuditHarness.DefaultSelect(p);
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int act = EraDuelEventAuditHarness.FindAct(p, 79921);
                if (act >= 0) return p.Chain(act);
                return p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59871:glass_dress", out _), "Expected duel:59871:glass_dress");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59873:equip", out _), "Expected duel:59873:equip");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79927:shoot", out _), "Expected duel:79927:shoot");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79921:equip", out _), "Expected duel:79921:equip");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79921:serve", out _), "Expected duel:79921:serve");
    }

    [Test]
    public void Lua_DotZin_39820_39824_BattleAct_TriggersFire()
    {
        string lua = WrapLua(@"
Debug.AddCard(39820,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(39824,0,0,LOCATION_HAND,1,POS_FACEDOWN)
Debug.AddCard(46986414,0,0,LOCATION_HAND,2,POS_FACEDOWN)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
");
        bool did39820 = false, did39824 = false, enteredBattle = false, attacked = false;

        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!did39820)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 39820);
                    if (act >= 0) { did39820 = true; return p.Activate(act); }
                }
                if (!did39824)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 39824);
                    if (act >= 0) { did39824 = true; return p.Activate(act); }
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
                if (!attacked)
                {
                    for (int i = 0; i < p.Attackers.Count; i++)
                        if (p.Attackers[i].Card.Code == 38033121) { attacked = true; return p.Attack(i); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectCard && !did39824)
            {
                // Discard 46986414 (keep 39824 in hand)
                for (int i = 0; i < p.Cards.Count; i++)
                    if (p.Cards[i].Card.Code == 46986414) return p.Select(new[] { i });
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39820:zin_steal", out _), "Expected duel:39820:zin_steal");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39820:zin_expose", out _), "Expected duel:39820:zin_expose");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39824:zin_expose", out _), "Expected duel:39824:zin_expose");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39824:zin_soften", out _), "Expected duel:39824:zin_soften");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39820:zin_act_female", out _), "Expected duel:39820:zin_act_female");
    }

    [Test]
    public void Lua_BestialLust_39940_79950_79953_TriggersFire()
    {
        // Scenario A: 39940 destroys 38033121 by battle -> 39940:capture; then Main2/End -> 79950:reaction_pack
        string lua1 = WrapLua(@"
Debug.AddCard(39940,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(79950,0,0,LOCATION_SZONE,0,POS_FACEUP)
Debug.AddCard(79953,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
");
        bool enteredBattle1 = false, attacked1 = false, endedBattle1 = false;

        var (_, hits1) = EraDuelEventAuditHarness.RunLuaScenario(lua1, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!enteredBattle1 && p.CanBattlePhase)
                {
                    enteredBattle1 = true;
                    return p.BattlePhase();
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!attacked1)
                {
                    for (int i = 0; i < p.Attackers.Count; i++)
                        if (p.Attackers[i].Card.Code == 39940) { attacked1 = true; return p.Attack(i); }
                }
                if (!endedBattle1)
                {
                    endedBattle1 = true;
                    return p.Main2();
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int act = EraDuelEventAuditHarness.FindAct(p, 39940);
                if (act >= 0) return p.Chain(act);
                return p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits1, "duel:39940:capture", out _), "Expected duel:39940:capture");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits1, "duel:79950:reaction_pack", out _), "Expected duel:79950:reaction_pack");

        // Scenario B: 79953 captures 38033121 using 39941 -> 79953:capture; then 39940 direct attacks -> 39940:direct_attack
        string lua2 = WrapLua(@"
Debug.AddCard(39940,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39941,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(79953,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
");
        bool did79953 = false, enteredBattle2 = false, attacked2 = false;

        var (_, hits2) = EraDuelEventAuditHarness.RunLuaScenario(lua2, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!did79953)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 79953);
                    if (act >= 0) { did79953 = true; return p.Activate(act); }
                }
                if (!enteredBattle2 && p.CanBattlePhase)
                {
                    enteredBattle2 = true;
                    return p.BattlePhase();
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!attacked2)
                {
                    for (int i = 0; i < p.Attackers.Count; i++)
                        if (p.Attackers[i].Card.Code == 39940) { attacked2 = true; return p.Attack(i); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectCard)
            {
                for (int i = 0; i < p.Cards.Count; i++)
                    if (p.Cards[i].Card.Code == 39941) return p.Select(new[] { i });
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits2, "duel:79953:capture", out _), "Expected duel:79953:capture");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits2, "duel:39940:direct_attack", out _), "Expected duel:39940:direct_attack");
    }

    [Test]
    public void Lua_Conjuring_99580_99581_TriggersFire()
    {
        string lua = WrapLua(@"
Debug.AddCard(79585,0,0,LOCATION_SZONE,5,POS_FACEUP)
Debug.AddCard(1669,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(99580,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(99581,0,0,LOCATION_HAND,1,POS_FACEDOWN)
Debug.AddCard(79580,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
");
        bool did99580 = false, did99581 = false;

        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!did99580)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 99580);
                    if (act >= 0) { did99580 = true; return p.Activate(act); }
                }
                if (!did99581)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 99581);
                    if (act >= 0) { did99581 = true; return p.Activate(act); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:99580:cross", out _), "Expected duel:99580:cross");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:99581:scales", out _), "Expected duel:99581:scales");
    }

    [Test]
    public void Lua_ERANSOM_179717_PublishAndBanishPublish_TriggersFire()
    {
        // Scenario A: activate 179717 without DUEL_SIMPLE_AI so P1's Option prompt reaches C# (choose option 2 = reject blackmail -> 179717:publish)
        string lua1 = @"EraGenderTable={[38033121]=1,[46986414]=2}
EraCharacterTable={}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(179717,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.ReloadFieldEnd()
";
        bool did179717 = false;

        var (_, hits1) = EraDuelEventAuditHarness.RunLuaScenario(lua1, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!did179717)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 179717);
                    if (act >= 0) { did179717 = true; return p.Activate(act); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.Option)
                return p.Choose(p.Values.Count > 2 ? 2 : 0);
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits1, "duel:179717:publish", out _), "Expected duel:179717:publish");

        // Scenario B: banish 179717 from Deck via Gold Sarcophagus (75500286) -> EVENT_REMOVE triggers 179717:banish_publish
        string lua2 = WrapLua(@"
Debug.AddCard(75500286,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(179717,0,0,LOCATION_DECK,0,POS_FACEDOWN)
");
        bool usedSarc = false;
        var (_, hits2) = EraDuelEventAuditHarness.RunLuaScenario(lua2, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!usedSarc)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 75500286);
                    if (act >= 0) { usedSarc = true; return p.Activate(act); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int act = EraDuelEventAuditHarness.FindAct(p, 179717);
                if (act >= 0) return p.Chain(act);
                return p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits2, "duel:179717:banish_publish", out _), "Expected duel:179717:banish_publish");
    }
}
