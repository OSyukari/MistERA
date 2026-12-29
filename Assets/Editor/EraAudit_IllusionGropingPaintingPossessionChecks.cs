using System;
using System.Collections.Generic;
using System.Linq;
using MistEra.Duels.Ocg;
using NUnit.Framework;

/// <summary>
/// End-to-end EditMode audit tests for EraIllusionEyes (22 events), EraGropingMagician (22 events),
/// EraPainting (8 events), and EraPossession (9 events) — 61 events total:
/// 1) Real EventInstance + COM execution via EraDuelEventAuditHarness.RunDuelEvent(...)
///    covering all 61 events across gender/branch/fallback paths and eligibility gates.
/// 2) Live OcgDuel Lua scenarios via EraDuelEventAuditHarness.RunLuaScenario(...)
///    verifying Stage.Notify("duel:&lt;id&gt;:&lt;trigger&gt;", ...) emission and COM polarity.
/// </summary>
public class EraAudit_IllusionGropingPaintingPossessionChecks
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
            38033121, 89631139, 88001, 88003, 188005, 188009, 39880, 79705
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
    // PART 1: EraIllusionEyes — All 22 Events
    // =========================================================================

    [Test]
    public void IllusionEyes_88001_88002_88003_88004_All6Events_Succeed()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("EyesMaleOwner", isMale: true);
        var femOwner = EraDuelEventAuditHarness.CreateActor("EyesFemOwner", isMale: false);
        var opp = EraDuelEventAuditHarness.CreateActor("EyesOpp", isMale: false);
        var target = EraDuelEventAuditHarness.CreateActor("EyesTarget", isMale: false);

        // 88001_bind & 88001_end (Male owner -> paired COMs; Female owner -> solo fallback for missionary)
        EraDuelEventAuditHarness.RunDuelEvent(88001, "bind", target, MakeScopes(maleOwner, opp, null, target))
            .AssertSucceeded("EraDuel_88001_bind_male");
        EraDuelEventAuditHarness.RunDuelEvent(88001, "bind", target, MakeScopes(femOwner, opp, null, target))
            .AssertSucceeded("EraDuel_88001_bind_fem");
        EraDuelEventAuditHarness.RunDuelEvent(88001, "end", target, MakeScopes(maleOwner, opp, null, target))
            .AssertSucceeded("EraDuel_88001_end_male");
        EraDuelEventAuditHarness.RunDuelEvent(88001, "end", target, MakeScopes(femOwner, opp, null, target))
            .AssertSucceeded("EraDuel_88001_end_fem");

        // 88002_bind & 88002_end
        EraDuelEventAuditHarness.RunDuelEvent(88002, "bind", target, MakeScopes(maleOwner, opp, null, target))
            .AssertSucceeded("EraDuel_88002_bind");
        EraDuelEventAuditHarness.RunDuelEvent(88002, "end", target, MakeScopes(maleOwner, opp, null, target))
            .AssertSucceeded("EraDuel_88002_end");

        // 88003_battle (requires Male/penis owner for com_sex_oral_P)
        EraDuelEventAuditHarness.RunDuelEvent(88003, "battle", target, MakeScopes(maleOwner, opp, null, target))
            .AssertSucceeded("EraDuel_88003_battle");

        // 88004_box
        EraDuelEventAuditHarness.RunDuelEvent(88004, "box", target, MakeScopes(maleOwner, opp, null, target))
            .AssertSucceeded("EraDuel_88004_box");
    }

    [Test]
    public void IllusionEyes_88005_188005_All7Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("EyesOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("EyesOpp", isMale: false);
        var target = EraDuelEventAuditHarness.CreateActor("EyesTarget", isMale: false);

        EraDuelEventAuditHarness.RunDuelEvent(88005, "absorb", target, MakeScopes(owner, opp, null, target))
            .AssertSucceeded("EraDuel_88005_absorb");
        EraDuelEventAuditHarness.RunDuelEvent(88005, "shield", target, MakeScopes(owner, opp, null, target))
            .AssertSucceeded("EraDuel_88005_shield");
        EraDuelEventAuditHarness.RunDuelEvent(88005, "awaken", owner, MakeScopes(owner, opp, null, owner))
            .AssertSucceeded("EraDuel_88005_awaken");

        EraDuelEventAuditHarness.RunDuelEvent(188005, "banish", target, MakeScopes(owner, opp, null, target))
            .AssertSucceeded("EraDuel_188005_banish");
        EraDuelEventAuditHarness.RunDuelEvent(188005, "banish_other", owner, MakeScopes(owner, opp, null, owner))
            .AssertSucceeded("EraDuel_188005_banish_other");
        EraDuelEventAuditHarness.RunDuelEvent(188005, "shield", owner, MakeScopes(owner, opp, null, owner))
            .AssertSucceeded("EraDuel_188005_shield");
        EraDuelEventAuditHarness.RunDuelEvent(188005, "return", target, MakeScopes(owner, opp, null, target))
            .AssertSucceeded("EraDuel_188005_return");
    }

    [Test]
    public void IllusionEyes_88008_88009_188009_88010_88011_All9Events_Succeed()
    {
        var maleMaster = EraDuelEventAuditHarness.CreateActor("EyesMaster", isMale: true);
        var femMaster = EraDuelEventAuditHarness.CreateActor("EyesFemMaster", isMale: false);
        var femOpp = EraDuelEventAuditHarness.CreateActor("EyesFemOpp", isMale: false);
        var target = EraDuelEventAuditHarness.CreateActor("EyesTarget", isMale: false);

        // 88008_battle (duelCounters=0 Restrict & duelCounters=1 Mimic Princess)
        EraDuelEventAuditHarness.RunDuelEvent(88008, "battle", femOpp, MakeScopes(maleMaster, femOpp),
            Append(("duelCounters", "0")))
            .AssertSucceeded("EraDuel_88008_battle_restrict");
        EraDuelEventAuditHarness.RunDuelEvent(88008, "battle", femOpp, MakeScopes(maleMaster, femOpp),
            Append(("duelCounters", "1")))
            .AssertSucceeded("EraDuel_88008_battle_princess");

        // 88009_generate (duelCounters=0 & duelCounters=1) & 88009_banish
        EraDuelEventAuditHarness.RunDuelEvent(88009, "generate", maleMaster, MakeScopes(maleMaster, femOpp),
            Append(("duelCounters", "0")))
            .AssertSucceeded("EraDuel_88009_generate_0");
        EraDuelEventAuditHarness.RunDuelEvent(88009, "generate", maleMaster, MakeScopes(maleMaster, femOpp),
            Append(("duelCounters", "1")))
            .AssertSucceeded("EraDuel_88009_generate_1");
        EraDuelEventAuditHarness.RunDuelEvent(88009, "banish", target, MakeScopes(maleMaster, femOpp, null, target))
            .AssertSucceeded("EraDuel_88009_banish");

        // 188009 (Moon Maiden on opp's side: duelOwner=femOpp, duelOpponent=maleMaster)
        EraDuelEventAuditHarness.RunDuelEvent(188009, "generate", femOpp, MakeScopes(femOpp, maleMaster))
            .AssertSucceeded("EraDuel_188009_generate");
        EraDuelEventAuditHarness.RunDuelEvent(188009, "service", femOpp, MakeScopes(femOpp, maleMaster))
            .AssertSucceeded("EraDuel_188009_service");
        EraDuelEventAuditHarness.RunDuelEvent(188009, "defend", femOpp, MakeScopes(femOpp, maleMaster))
            .AssertSucceeded("EraDuel_188009_defend");

        // 88010_reveal & 88010_expose (monster=0 & duelist=1)
        EraDuelEventAuditHarness.RunDuelEvent(88010, "reveal", femOpp, MakeScopes(maleMaster, femOpp))
            .AssertSucceeded("EraDuel_88010_reveal");
        EraDuelEventAuditHarness.RunDuelEvent(88010, "expose", target, MakeScopes(maleMaster, femOpp, null, target),
            Append(("duelCounters", "0")))
            .AssertSucceeded("EraDuel_88010_expose_monster");
        EraDuelEventAuditHarness.RunDuelEvent(88010, "expose", femOpp, MakeScopes(maleMaster, femOpp, null, femOpp),
            Append(("duelCounters", "1")))
            .AssertSucceeded("EraDuel_88010_expose_duelist");

        // 88011_intercept (Male & Female owner; Restrict=0 & Mimic Princess=1)
        EraDuelEventAuditHarness.RunDuelEvent(88011, "intercept", target, MakeScopes(maleMaster, femOpp, null, target),
            Append(("duelCounters", "0")))
            .AssertSucceeded("EraDuel_88011_intercept_male_restrict");
        EraDuelEventAuditHarness.RunDuelEvent(88011, "intercept", target, MakeScopes(femMaster, femOpp, null, target),
            Append(("duelCounters", "1")))
            .AssertSucceeded("EraDuel_88011_intercept_fem_princess");
    }

    [Test]
    public void IllusionEyes_EligibilityGates_RejectInvalidActors()
    {
        var femOwner = EraDuelEventAuditHarness.CreateActor("FemOwner", isMale: false);
        var femOpp = EraDuelEventAuditHarness.CreateActor("FemOpp", isMale: false);
        var target = EraDuelEventAuditHarness.CreateActor("Target", isMale: false);
        var tempOwner = EraDuelEventAuditHarness.CreateActor("TempOwner", isMale: true, temporary: true);
        var tempTarget = EraDuelEventAuditHarness.CreateActor("TempTarget", isMale: false, temporary: true);

        // 88003_battle requires HasPenis("duelOwner")
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(88003, "battle", target, MakeScopes(femOwner, femOpp, null, target)).Started);
        // 188009_service & 188009_defend require HasPenis("duelOpponent")
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(188009, "service", femOpp, MakeScopes(femOpp, femOwner)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(188009, "defend", femOpp, MakeScopes(femOpp, femOwner)).Started);
        // Temporary-only actors rejected on paired & solo triggers
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(88001, "bind", tempTarget, MakeScopes(tempOwner, tempTarget, null, tempTarget)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(88004, "box", tempTarget, MakeScopes(tempOwner, tempTarget, null, tempTarget)).Started);
    }

    // =========================================================================
    // PART 2: EraGropingMagician — All 22 Events
    // =========================================================================

    [Test]
    public void GropingMagician_39690_39691_39692_39693_All22Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("GropingOwner", isMale: true);
        var femOpp = EraDuelEventAuditHarness.CreateActor("GropingOpp", isMale: false);
        var femTarget = EraDuelEventAuditHarness.CreateActor("GropingTarget", isMale: false);
        var maleTarget = EraDuelEventAuditHarness.CreateActor("GropingMaleTarget", isMale: true);

        foreach (string trig in new[] { "grope", "equip", "attack_stop", "battle", "reaction" })
            EraDuelEventAuditHarness.RunDuelEvent(39690, trig, femTarget, MakeScopes(owner, femOpp, null, femTarget))
                .AssertSucceeded($"EraDuel_39690_{trig}");
        EraDuelEventAuditHarness.RunDuelEvent(39690, "battle_direct", femOpp, MakeScopes(owner, femOpp))
            .AssertSucceeded("EraDuel_39690_battle_direct");

        foreach (string trig in new[] { "grope", "equip", "battle", "reaction" })
            EraDuelEventAuditHarness.RunDuelEvent(39691, trig, femTarget, MakeScopes(owner, femOpp, null, femTarget))
                .AssertSucceeded($"EraDuel_39691_{trig}");
        EraDuelEventAuditHarness.RunDuelEvent(39691, "battle_direct", femOpp, MakeScopes(owner, femOpp))
            .AssertSucceeded("EraDuel_39691_battle_direct");

        foreach (string trig in new[] { "grope", "equip", "battle", "reaction" })
            EraDuelEventAuditHarness.RunDuelEvent(39692, trig, femTarget, MakeScopes(owner, femOpp, null, femTarget))
                .AssertSucceeded($"EraDuel_39692_{trig}");
        EraDuelEventAuditHarness.RunDuelEvent(39692, "battle_direct", femOpp, MakeScopes(owner, femOpp))
            .AssertSucceeded("EraDuel_39692_battle_direct");
        // 39692 also works on Male targets
        EraDuelEventAuditHarness.RunDuelEvent(39692, "grope", maleTarget, MakeScopes(owner, femOpp, null, maleTarget))
            .AssertSucceeded("EraDuel_39692_grope_male");

        foreach (string trig in new[] { "grope", "equip", "attack_stop", "battle", "reaction" })
            EraDuelEventAuditHarness.RunDuelEvent(39693, trig, femTarget, MakeScopes(owner, femOpp, null, femTarget))
                .AssertSucceeded($"EraDuel_39693_{trig}");
        EraDuelEventAuditHarness.RunDuelEvent(39693, "battle_direct", femOpp, MakeScopes(owner, femOpp))
            .AssertSucceeded("EraDuel_39693_battle_direct");
        // 39693 also works on Male targets
        EraDuelEventAuditHarness.RunDuelEvent(39693, "grope", maleTarget, MakeScopes(owner, femOpp, null, maleTarget))
            .AssertSucceeded("EraDuel_39693_grope_male");
    }

    [Test]
    public void GropingMagician_EligibilityGates_EnforceAnatomyAndDefined()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("GropingOwner", isMale: true);
        var maleTarget = EraDuelEventAuditHarness.CreateActor("MaleTarget", isMale: true);
        var tempTarget = EraDuelEventAuditHarness.CreateActor("TempTarget", isMale: false, temporary: true);

        // 39691 requires vagina
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(39691, "grope", maleTarget, MakeScopes(owner, maleTarget, null, maleTarget)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(39691, "battle_direct", maleTarget, MakeScopes(owner, maleTarget)).Started);
        // Temporary-only target rejected
        foreach (int cardId in new[] { 39690, 39691, 39692, 39693 })
            Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(cardId, "grope", tempTarget, MakeScopes(owner, tempTarget, null, tempTarget)).Started);
    }

    // =========================================================================
    // PART 3: EraPainting — All 8 Events
    // =========================================================================

    [Test]
    public void Painting_All8Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("PaintOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("PaintOpp", isMale: false);
        var target = EraDuelEventAuditHarness.CreateActor("PaintTarget", isMale: false);

        foreach (var (cardId, trig) in new[]
        {
            (59710, "paint_over"),
            (59710, "reaction"),
            (59711, "capture"),
            (79701, "painting_capture"),
            (79703, "banquet_capture"),
            (79704, "painting_capture"),
            (79705, "summon"),
            (79705, "repaint")
        })
        {
            EraDuelEventAuditHarness.RunDuelEvent(cardId, trig, target, MakeScopes(owner, opp, null, target))
                .AssertSucceeded($"EraDuel_{cardId}_{trig}");
        }
    }

    [Test]
    public void Painting_EligibilityGates_RejectTemporaryOnlyTarget()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("PaintOwner", isMale: true);
        var tempTarget = EraDuelEventAuditHarness.CreateActor("TempPaintTarget", isMale: false, temporary: true);

        foreach (var (cardId, trig) in new[]
        {
            (59710, "paint_over"), (59710, "reaction"), (59711, "capture"),
            (79701, "painting_capture"), (79703, "banquet_capture"),
            (79704, "painting_capture"), (79705, "summon"), (79705, "repaint")
        })
        {
            Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(cardId, trig, tempTarget, MakeScopes(owner, tempTarget, null, tempTarget)).Started);
        }
    }

    // =========================================================================
    // PART 4: EraPossession — All 9 Events
    // =========================================================================

    [Test]
    public void Possession_All9Events_Succeed()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("PossMaleOwner", isMale: true);
        var femOpp = EraDuelEventAuditHarness.CreateActor("PossFemOpp", isMale: false);
        var possessed = EraDuelEventAuditHarness.CreateActor("PossHost", isMale: false);
        var victim = EraDuelEventAuditHarness.CreateActor("PossVictim", isMale: false);

        // 99790: attack (doer=duelSource, receiver=duelTargets) & attack_direct (doer=duelSource, receiver=duelOpponent)
        EraDuelEventAuditHarness.RunDuelEvent(99790, "attack", victim, MakeScopes(maleOwner, femOpp, possessed, victim))
            .AssertSucceeded("EraDuel_99790_attack");
        EraDuelEventAuditHarness.RunDuelEvent(99790, "attack_direct", femOpp, MakeScopes(maleOwner, femOpp, possessed))
            .AssertSucceeded("EraDuel_99790_attack_direct");

        // 99791: attack & attack_direct
        EraDuelEventAuditHarness.RunDuelEvent(99791, "attack", victim, MakeScopes(maleOwner, femOpp, possessed, victim))
            .AssertSucceeded("EraDuel_99791_attack");
        EraDuelEventAuditHarness.RunDuelEvent(99791, "attack_direct", femOpp, MakeScopes(maleOwner, femOpp, possessed))
            .AssertSucceeded("EraDuel_99791_attack_direct");

        // 99792: endPhase_1 (2 loops masturbate), endPhase_2 (3 loops oral_P), endPhase_3 (4 loops cowgirl), attack, attack_direct
        EraDuelEventAuditHarness.RunDuelEvent(99792, "endPhase_1", possessed, MakeScopes(maleOwner, femOpp, possessed, possessed))
            .AssertSucceeded("EraDuel_99792_endPhase_1");
        EraDuelEventAuditHarness.RunDuelEvent(99792, "endPhase_2", possessed, MakeScopes(maleOwner, femOpp, possessed, possessed))
            .AssertSucceeded("EraDuel_99792_endPhase_2");
        EraDuelEventAuditHarness.RunDuelEvent(99792, "endPhase_3", possessed, MakeScopes(maleOwner, femOpp, possessed, possessed))
            .AssertSucceeded("EraDuel_99792_endPhase_3");
        EraDuelEventAuditHarness.RunDuelEvent(99792, "attack", victim, MakeScopes(maleOwner, femOpp, possessed, victim))
            .AssertSucceeded("EraDuel_99792_attack");
        EraDuelEventAuditHarness.RunDuelEvent(99792, "attack_direct", femOpp, MakeScopes(maleOwner, femOpp, possessed))
            .AssertSucceeded("EraDuel_99792_attack_direct");
    }

    [Test]
    public void Possession_EligibilityGates_EnforceAnatomyAndPair()
    {
        var femOwner = EraDuelEventAuditHarness.CreateActor("PossFemOwner", isMale: false);
        var maleOwner = EraDuelEventAuditHarness.CreateActor("PossMaleOwner", isMale: true);
        var femOpp = EraDuelEventAuditHarness.CreateActor("PossFemOpp", isMale: false);
        var possessed = EraDuelEventAuditHarness.CreateActor("PossHost", isMale: false);
        var maleHost = EraDuelEventAuditHarness.CreateActor("PossMaleHost", isMale: true);
        var tempA = EraDuelEventAuditHarness.CreateActor("TempA", isMale: false, temporary: true);
        var tempB = EraDuelEventAuditHarness.CreateActor("TempB", isMale: false, temporary: true);

        // 99792 endPhase_2 & endPhase_3 require HasPenis("duelOwner")
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(99792, "endPhase_2", possessed, MakeScopes(femOwner, femOpp, possessed, possessed)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(99792, "endPhase_3", possessed, MakeScopes(femOwner, femOpp, possessed, possessed)).Started);
        // 99792 endPhase_3 requires Has("duelTargets", "vagina")
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(99792, "endPhase_3", maleHost, MakeScopes(maleOwner, femOpp, maleHost, maleHost)).Started);
        // Temporary-only pair rejected
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(99790, "attack", tempB, MakeScopes(maleOwner, femOpp, tempA, tempB)).Started);
    }

    // =========================================================================
    // PART 5: Live OcgDuel Lua Trigger Verification
    // =========================================================================

    [Test]
    public void Lua_IllusionEyes_88001_88002_88003_88009_TriggersFire()
    {
        // Scenario A: 88001 attacks opposing 38033121 -> binds (duel:88001:bind) -> End Phase (duel:88001:end)
        string lua88001 = WrapLua(@"
Debug.AddCard(88001,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
");
        bool bp1 = false, atk1 = false, end1 = false;
        var (_, hits88001) = EraDuelEventAuditHarness.RunLuaScenario(lua88001, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!bp1 && p.CanBattlePhase) { bp1 = true; return p.BattlePhase(); }
                if (!end1) { end1 = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!atk1)
                {
                    for (int i = 0; i < p.Attackers.Count; i++)
                        if (p.Attackers[i].Card.Code == 88001) { atk1 = true; return p.Attack(i); }
                }
                if (!end1) { end1 = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
                return p.Activatable.Any(a => a.Forced) ? p.Chain(0) : p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits88001, "duel:88001:bind", out _), "Expected duel:88001:bind");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits88001, "duel:88001:end", out _), "Expected duel:88001:end");

        // Scenario B: 88009 activates (duel:88009:generate), 88002 binds 38033121 (duel:88002:bind), End Phase (duel:88002:end)
        string lua88002 = WrapLua(@"
Debug.AddCard(88009,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(88001,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(88002,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
");
        bool did88009 = false, did88002 = false, end2 = false;
        var (_, hits88002) = EraDuelEventAuditHarness.RunLuaScenario(lua88002, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!did88009)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 88009);
                    if (act >= 0) { did88009 = true; return p.Activate(act); }
                }
                if (!did88002)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 88002);
                    if (act >= 0) { did88002 = true; return p.Activate(act); }
                }
                if (!end2) { end2 = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits88002, "duel:88009:generate", out _), "Expected duel:88009:generate");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits88002, "duel:88002:bind", out _), "Expected duel:88002:bind");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits88002, "duel:88002:end", out _), "Expected duel:88002:end");

        // Scenario C: 88003 attacks opposing 38033121 -> duel:88003:battle
        string lua88003 = WrapLua(@"
Debug.AddCard(88003,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
");
        bool bp3 = false, atk3 = false;
        var (_, hits88003) = EraDuelEventAuditHarness.RunLuaScenario(lua88003, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!bp3 && p.CanBattlePhase) { bp3 = true; return p.BattlePhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!atk3)
                {
                    for (int i = 0; i < p.Attackers.Count; i++)
                        if (p.Attackers[i].Card.Code == 88003) { atk3 = true; return p.Attack(i); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
                return p.Activatable.Any(a => a.Forced) ? p.Chain(0) : p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits88003, "duel:88003:battle", out _), "Expected duel:88003:battle");
    }

    [Test]
    public void Lua_GropingMagician_39690_39691_39692_39693_TriggersFire()
    {
        string lua = WrapLua(@"
Debug.AddCard(39690,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39691,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(39692,0,0,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
Debug.AddCard(39693,0,0,LOCATION_MZONE,3,POS_FACEUP_ATTACK)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
");
        var usedGrope = new HashSet<uint>();
        bool enteredBp = false;
        var attacked = new HashSet<uint>();

        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                foreach (uint code in new uint[] { 39690, 39691, 39692, 39693 })
                {
                    if (!usedGrope.Contains(code))
                    {
                        int act = EraDuelEventAuditHarness.FindAct(p, code);
                        if (act >= 0) { usedGrope.Add(code); return p.Activate(act); }
                    }
                }
                if (!enteredBp && p.CanBattlePhase) { enteredBp = true; return p.BattlePhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                foreach (uint code in new uint[] { 39690, 39691, 39692, 39693 })
                {
                    if (!attacked.Contains(code))
                    {
                        for (int i = 0; i < p.Attackers.Count; i++)
                            if (p.Attackers[i].Card.Code == code) { attacked.Add(code); return p.Attack(i); }
                    }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        }, maxSteps: 300);

        foreach (int id in new[] { 39690, 39691, 39692, 39693 })
        {
            Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, $"duel:{id}:grope", out _), $"Expected duel:{id}:grope");
            Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, $"duel:{id}:battle", out _), $"Expected duel:{id}:battle");
        }
    }

    [Test]
    public void Lua_Painting_79701_79703_79704_79705_TriggersFire()
    {
        // Scenario A: 79705 SS (summon) + 79701 SS + 79701 equip 38033121 (painting_capture) + 79705 repaint (repaint)
        string lua1 = WrapLua(@"
Debug.AddCard(79705,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(79701,0,0,LOCATION_HAND,1,POS_FACEDOWN)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
");
        int act79705 = 0;
        int act79701 = 0;
        var (_, hits1) = EraDuelEventAuditHarness.RunLuaScenario(lua1, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (act79705 == 0)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 79705);
                    if (act >= 0) { act79705++; return p.Activate(act); }
                }
                if (act79701 < 2)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 79701);
                    if (act >= 0) { act79701++; return p.Activate(act); }
                }
                if (act79705 == 1)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 79705);
                    if (act >= 0) { act79705++; return p.Activate(act); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits1, "duel:79705:summon", out _), "Expected duel:79705:summon");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits1, "duel:79701:painting_capture", out _), "Expected duel:79701:painting_capture");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits1, "duel:79705:repaint", out _), "Expected duel:79705:repaint");

        // Scenario B: 79704 from Hand equips 38033121 from GY -> duel:79704:painting_capture
        string lua2 = WrapLua(@"
Debug.AddCard(79704,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(38033121,0,0,LOCATION_GRAVE,0,POS_FACEUP)
");
        bool did79704 = false;
        var (_, hits2) = EraDuelEventAuditHarness.RunLuaScenario(lua2, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!did79704)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 79704);
                    if (act >= 0) { did79704 = true; return p.Activate(act); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits2, "duel:79704:painting_capture", out _), "Expected duel:79704:painting_capture");

        // Scenario C: 79703 + 79701 SS -> 79703 sends both to revive 38033121 (Lv6) from opp GY -> duel:79703:banquet_capture
        string lua3 = WrapLua(@"
Debug.AddCard(79703,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(79701,0,0,LOCATION_HAND,1,POS_FACEDOWN)
Debug.AddCard(38033121,1,1,LOCATION_GRAVE,0,POS_FACEUP)
");
        bool did79703Ss = false, did79701Ss = false, did79703Cap = false;
        var (_, hits3) = EraDuelEventAuditHarness.RunLuaScenario(lua3, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!did79703Ss)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 79703);
                    if (act >= 0) { did79703Ss = true; return p.Activate(act); }
                }
                if (!did79701Ss)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 79701);
                    if (act >= 0) { did79701Ss = true; return p.Activate(act); }
                }
                if (!did79703Cap)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 79703);
                    if (act >= 0) { did79703Cap = true; return p.Activate(act); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits3, "duel:79703:banquet_capture", out _), "Expected duel:79703:banquet_capture");
    }

    [Test]
    public void Lua_Possession_99790_99791_99792_TriggersFire()
    {
        // Scenario A: 99790 activated from hand via 79790 in Field Zone -> steals 38033121 -> attacks 89631139 -> duel:99790:attack
        string lua99790 = WrapLua(@"
Debug.AddCard(79790,0,0,LOCATION_SZONE,5,POS_FACEUP)
Debug.AddCard(99790,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(89631139,1,1,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
");
        bool did99790 = false, bp99790 = false, atk99790 = false;
        var (_, hits99790) = EraDuelEventAuditHarness.RunLuaScenario(lua99790, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!did99790)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 99790);
                    if (act >= 0) { did99790 = true; return p.Activate(act); }
                }
                if (!bp99790 && p.CanBattlePhase) { bp99790 = true; return p.BattlePhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!atk99790 && p.Attackers.Count > 0) { atk99790 = true; return p.Attack(0); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits99790, "duel:99790:attack", out _), "Expected duel:99790:attack");

        // Scenario B: 99791 activated from hand via 79790 in Field Zone -> steals 38033121 -> attacks 89631139 -> duel:99791:attack
        string lua99791 = WrapLua(@"
Debug.AddCard(79790,0,0,LOCATION_SZONE,5,POS_FACEUP)
Debug.AddCard(99791,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(89631139,1,1,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
");
        bool did99791 = false, bp99791 = false, atk99791 = false;
        var (_, hits99791) = EraDuelEventAuditHarness.RunLuaScenario(lua99791, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!did99791)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 99791);
                    if (act >= 0) { did99791 = true; return p.Activate(act); }
                }
                if (!bp99791 && p.CanBattlePhase) { bp99791 = true; return p.BattlePhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!atk99791 && p.Attackers.Count > 0) { atk99791 = true; return p.Attack(0); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits99791, "duel:99791:attack", out _), "Expected duel:99791:attack");

        // Scenario C: 99792 activated from hand via 79790 in Field Zone -> steals 38033121 -> End Phase -> duel:99792:endPhase_1
        string lua99792 = WrapLua(@"
Debug.AddCard(79790,0,0,LOCATION_SZONE,5,POS_FACEUP)
Debug.AddCard(99792,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
");
        bool did99792 = false, end99792 = false;
        var (_, hits99792) = EraDuelEventAuditHarness.RunLuaScenario(lua99792, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!did99792)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 99792);
                    if (act >= 0) { did99792 = true; return p.Activate(act); }
                }
                if (!end99792) { end99792 = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
                return p.Activatable.Count > 0 ? p.Chain(0) : p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        }, maxSteps: 200);
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits99792, "duel:99792:endPhase_1", out _), "Expected duel:99792:endPhase_1");
    }
}
