using System;
using System.Collections.Generic;
using System.Linq;
using MistEra.Duels.Ocg;
using NUnit.Framework;

/// <summary>
/// End-to-end EditMode audit tests for EraAlive (15 events) and EraLiveWin (2 events):
/// 1) Real EventInstance + COM execution via EraDuelEventAuditHarness.RunDuelEvent(...)
///    covering all 15 EraAlive events, both EraLiveWin events (all dice/coin/gender/fan-out branches),
///    and EraDuelEvents.cs Defined/Pair eligibility gates.
/// 2) Live OcgDuel Lua scenarios via EraDuelEventAuditHarness.RunLuaScenario(...)
///    verifying every Era.Trigger / Stage.Notify call in EraAlive & EraLiveWin cards.
/// </summary>
public class EraAudit_AliveLiveWinChecks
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
            36326160, 73810864, 9205573, 36609518, 14558127,
            59645, 59646, 59647, 159647, 59663, 59664, 59667, 59668, 59669
        };
        foreach (int id in females) sb.Append('[').Append(id).Append("]=1,");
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
    // PART 1: EraAlive — All 15 Events (8 narration-only + 7 AP events)
    // =========================================================================

    [Test]
    public void Alive_NarrationOnly_All8Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Owner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var kisikil = EraDuelEventAuditHarness.CreateActor("Kisikil", isMale: false);
        var lilla = EraDuelEventAuditHarness.CreateActor("Lilla", isMale: false);

        // 1. 59645_tip (duelSource)
        var r1 = EraDuelEventAuditHarness.RunDuelEvent(59645, "tip", kisikil, MakeScopes(owner, opp, source: kisikil));
        r1.AssertSucceeded("EraDuel_59645_tip");

        // 2. 59646_tip (duelSource)
        var r2 = EraDuelEventAuditHarness.RunDuelEvent(59646, "tip", lilla, MakeScopes(owner, opp, source: lilla));
        r2.AssertSucceeded("EraDuel_59646_tip");

        // 3. 59647_summon (duelTargets = 159647 token)
        var r3 = EraDuelEventAuditHarness.RunDuelEvent(59647, "summon", kisikil, MakeScopes(owner, opp, source: kisikil, kisikil));
        r3.AssertSucceeded("EraDuel_59647_summon");

        // 4. 59647_destroy_open (duelSource)
        var r4 = EraDuelEventAuditHarness.RunDuelEvent(59647, "destroy_open", kisikil, MakeScopes(owner, opp, source: kisikil));
        r4.AssertSucceeded("EraDuel_59647_destroy_open");

        // 5. 59647_destroy_close (duelSource)
        var r5 = EraDuelEventAuditHarness.RunDuelEvent(59647, "destroy_close", kisikil, MakeScopes(owner, opp, source: kisikil));
        r5.AssertSucceeded("EraDuel_59647_destroy_close");

        // 6. 79695_fee (duelOwner; Spell source is null -> selfActor = owner)
        var r6 = EraDuelEventAuditHarness.RunDuelEvent(79695, "fee", owner, MakeScopes(owner, opp));
        r6.AssertSucceeded("EraDuel_79695_fee");

        // 7. 79696_price (duelOwner)
        var r7 = EraDuelEventAuditHarness.RunDuelEvent(79696, "price", owner, MakeScopes(owner, opp));
        r7.AssertSucceeded("EraDuel_79696_price");

        // 8. 99696_trojan (duelOwner)
        var r8 = EraDuelEventAuditHarness.RunDuelEvent(99696, "trojan", owner, MakeScopes(owner, opp));
        r8.AssertSucceeded("EraDuel_99696_trojan");
    }

    [Test]
    public void Alive_59647_Phantom_AllGenders_AndGate()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Owner", isMale: true);
        var phantom = EraDuelEventAuditHarness.CreateActor("Phantom", isMale: false);

        // Female opponent
        var femOpp = EraDuelEventAuditHarness.CreateActor("FemOpp", isMale: false);
        EraDuelEventAuditHarness.RunDuelEvent(59647, "phantom", phantom, MakeScopes(owner, femOpp, source: phantom),
            new Dictionary<string, List<string>> { ["duelCounters"] = new List<string> { "400" } })
            .AssertSucceeded("EraDuel_59647_phantom (Female)");

        // Male opponent
        var maleOpp = EraDuelEventAuditHarness.CreateActor("MaleOpp", isMale: true);
        EraDuelEventAuditHarness.RunDuelEvent(59647, "phantom", phantom, MakeScopes(owner, maleOpp, source: phantom),
            new Dictionary<string, List<string>> { ["duelCounters"] = new List<string> { "400" } })
            .AssertSucceeded("EraDuel_59647_phantom (Male)");

        // Futanari opponent
        var futaOpp = EraDuelEventAuditHarness.CreateActor("FutaOpp", isMale: false, futanari: true);
        EraDuelEventAuditHarness.RunDuelEvent(59647, "phantom", phantom, MakeScopes(owner, futaOpp, source: phantom),
            new Dictionary<string, List<string>> { ["duelCounters"] = new List<string> { "400" } })
            .AssertSucceeded("EraDuel_59647_phantom (Futanari)");

        // Undefined (temporary) opponent must be rejected by Defined("duelOpponent")
        var tempOpp = EraDuelEventAuditHarness.CreateActor("TempOpp", isMale: false, temporary: true);
        var gated = EraDuelEventAuditHarness.RunDuelEvent(59647, "phantom", phantom, MakeScopes(owner, tempOpp, source: phantom));
        Assert.IsFalse(gated.Started, "EraDuel_59647_phantom should reject undefined duelOpponent");
    }

    [Test]
    public void Alive_79695_Channel_Kisikil_Lilla_Captive_AndGate()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Owner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var kisikil = EraDuelEventAuditHarness.CreateActor("Kisikil", isMale: false);
        var lilla = EraDuelEventAuditHarness.CreateActor("Lilla", isMale: false);
        var captive = EraDuelEventAuditHarness.CreateActor("Captive", isMale: false);
        var tempTarget = EraDuelEventAuditHarness.CreateActor("TempTarget", isMale: false, temporary: true);

        // 79695 is a Field Spell (duelSource empty, selfActor = owner)
        EraDuelEventAuditHarness.RunDuelEvent(79695, "channel_kisikil", owner, MakeScopes(owner, opp, null, kisikil),
            new Dictionary<string, List<string>> { ["duelCounters"] = new List<string> { "100" } })
            .AssertSucceeded("EraDuel_79695_channel_kisikil");

        EraDuelEventAuditHarness.RunDuelEvent(79695, "channel_lilla", owner, MakeScopes(owner, opp, null, lilla),
            new Dictionary<string, List<string>> { ["duelCounters"] = new List<string> { "100" } })
            .AssertSucceeded("EraDuel_79695_channel_lilla");

        EraDuelEventAuditHarness.RunDuelEvent(79695, "channel_captive", owner, MakeScopes(owner, opp, null, captive),
            new Dictionary<string, List<string>> { ["duelCounters"] = new List<string> { "100" } })
            .AssertSucceeded("EraDuel_79695_channel_captive");

        Assert.IsFalse(
            EraDuelEventAuditHarness.RunDuelEvent(79695, "channel_captive", owner, MakeScopes(owner, opp, null, tempTarget)).Started,
            "EraDuel_79695_channel_captive should reject undefined duelTargets");
    }

    [Test]
    public void Alive_79697_Abduct_And_Dump_AndGate()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Owner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var captive1 = EraDuelEventAuditHarness.CreateActor("Captive1", isMale: false);
        var captive2 = EraDuelEventAuditHarness.CreateActor("Captive2", isMale: false);
        var tempTarget = EraDuelEventAuditHarness.CreateActor("TempTarget", isMale: false, temporary: true);

        EraDuelEventAuditHarness.RunDuelEvent(79697, "abduct", owner, MakeScopes(owner, opp, null, captive1))
            .AssertSucceeded("EraDuel_79697_abduct");

        EraDuelEventAuditHarness.RunDuelEvent(79697, "dump", owner, MakeScopes(owner, opp, null, captive2),
            new Dictionary<string, List<string>> { ["duelCounters"] = new List<string> { "1800" } })
            .AssertSucceeded("EraDuel_79697_dump");

        Assert.IsFalse(
            EraDuelEventAuditHarness.RunDuelEvent(79697, "abduct", owner, MakeScopes(owner, opp, null, tempTarget)).Started,
            "EraDuel_79697_abduct should reject undefined duelTargets");
        Assert.IsFalse(
            EraDuelEventAuditHarness.RunDuelEvent(79697, "dump", owner, MakeScopes(owner, opp, null, tempTarget)).Started,
            "EraDuel_79697_dump should reject undefined duelTargets");
    }

    [Test]
    public void Alive_99697_Tempt_FemaleAndMale_AndGate()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Owner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var femTarget = EraDuelEventAuditHarness.CreateActor("FemTarget", isMale: false);
        var maleTarget = EraDuelEventAuditHarness.CreateActor("MaleTarget", isMale: true);
        var tempTarget = EraDuelEventAuditHarness.CreateActor("TempTarget", isMale: false, temporary: true);

        EraDuelEventAuditHarness.RunDuelEvent(99697, "tempt", owner, MakeScopes(owner, opp, null, femTarget))
            .AssertSucceeded("EraDuel_99697_tempt (Female)");

        EraDuelEventAuditHarness.RunDuelEvent(99697, "tempt", owner, MakeScopes(owner, opp, null, maleTarget))
            .AssertSucceeded("EraDuel_99697_tempt (Male)");

        Assert.IsFalse(
            EraDuelEventAuditHarness.RunDuelEvent(99697, "tempt", owner, MakeScopes(owner, opp, null, tempTarget)).Started,
            "EraDuel_99697_tempt should reject undefined duelTargets");
    }

    // =========================================================================
    // PART 2: EraLiveWin — Both 99674 Events (all dice/gender/fan-out branches)
    // =========================================================================

    [Test]
    public void LiveWin_99674_BonusHeads_MaleOwner_AllDiceBranches()
    {
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);

        // Die 1 -> Timeout + Overtime (masturbate)
        var owner1 = EraDuelEventAuditHarness.CreateActor("Owner1", isMale: true);
        var twin1 = EraDuelEventAuditHarness.CreateActor("Kisikil1", isMale: false);
        EraDuelEventAuditHarness.RunDuelEvent(99674, "bonus_heads", owner1, MakeScopes(owner1, opp, null, twin1),
            new Dictionary<string, List<string>> { ["duelCounters"] = new List<string> { "1" } })
            .AssertSucceeded("EraDuel_99674_bonus_heads (Male, die=1 overtime)");

        // Die 4 -> Satisfied + Free Pass (paizuri/oral)
        var owner2 = EraDuelEventAuditHarness.CreateActor("Owner2", isMale: true);
        var twin2 = EraDuelEventAuditHarness.CreateActor("Kisikil2", isMale: false);
        EraDuelEventAuditHarness.RunDuelEvent(99674, "bonus_heads", owner2, MakeScopes(owner2, opp, null, twin2),
            new Dictionary<string, List<string>> { ["duelCounters"] = new List<string> { "4" } })
            .AssertSucceeded("EraDuel_99674_bonus_heads (Male, die=4 freepass)");

        // Die 6 -> Satisfied + Drained + Free Pass
        var owner3 = EraDuelEventAuditHarness.CreateActor("Owner3", isMale: true);
        var twin3 = EraDuelEventAuditHarness.CreateActor("Lilla3", isMale: false);
        EraDuelEventAuditHarness.RunDuelEvent(99674, "bonus_heads", owner3, MakeScopes(owner3, opp, null, twin3),
            new Dictionary<string, List<string>> { ["duelCounters"] = new List<string> { "6" } })
            .AssertSucceeded("EraDuel_99674_bonus_heads (Male, die=6 drained+freepass)");
    }

    [Test]
    public void LiveWin_99674_BonusHeads_FemaleAndFutanariOwner_AndTwoTwinFanOut()
    {
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);

        // Female owner -> paired_caress fallback in stage2 and freepass
        var femOwner = EraDuelEventAuditHarness.CreateActor("FemOwner", isMale: false);
        var twinFem = EraDuelEventAuditHarness.CreateActor("KisikilFem", isMale: false);
        EraDuelEventAuditHarness.RunDuelEvent(99674, "bonus_heads", femOwner, MakeScopes(femOwner, opp, null, twinFem),
            new Dictionary<string, List<string>> { ["duelCounters"] = new List<string> { "4" } })
            .AssertSucceeded("EraDuel_99674_bonus_heads (Female owner fallback)");

        // Futanari owner -> penetration path
        var futaOwner = EraDuelEventAuditHarness.CreateActor("FutaOwner", isMale: false, futanari: true);
        var twinFuta = EraDuelEventAuditHarness.CreateActor("LillaFuta", isMale: false);
        EraDuelEventAuditHarness.RunDuelEvent(99674, "bonus_heads", futaOwner, MakeScopes(futaOwner, opp, null, twinFuta),
            new Dictionary<string, List<string>> { ["duelCounters"] = new List<string> { "3" } })
            .AssertSucceeded("EraDuel_99674_bonus_heads (Futanari owner)");

        // Two-twin sharedGroupOpening fan-out
        var fanOwner = EraDuelEventAuditHarness.CreateActor("FanOwner", isMale: true);
        var ki = EraDuelEventAuditHarness.CreateActor("FanKisikil", isMale: false);
        var lil = EraDuelEventAuditHarness.CreateActor("FanLilla", isMale: false);
        EraDuelEventAuditHarness.RunDuelEvent(99674, "bonus_heads", fanOwner, MakeScopes(fanOwner, opp, null, ki, lil),
            new Dictionary<string, List<string>> { ["duelCounters"] = new List<string> { "4" } })
            .AssertSucceeded("EraDuel_99674_bonus_heads (2-twin fan-out)");
    }

    [Test]
    public void LiveWin_99674_BonusTails_AllBranches_AndTwoTwinFanOut()
    {
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);

        // Male owner, die 2 -> Time Up + Overtime
        var owner1 = EraDuelEventAuditHarness.CreateActor("Owner1", isMale: true);
        var twin1 = EraDuelEventAuditHarness.CreateActor("Kisikil1", isMale: false);
        EraDuelEventAuditHarness.RunDuelEvent(99674, "bonus_tails", owner1, MakeScopes(owner1, opp, null, twin1),
            new Dictionary<string, List<string>> { ["duelCounters"] = new List<string> { "2" } })
            .AssertSucceeded("EraDuel_99674_bonus_tails (Male, die=2 overtime)");

        // Male owner, die 5 -> Satisfied + Free Pass
        var owner2 = EraDuelEventAuditHarness.CreateActor("Owner2", isMale: true);
        var twin2 = EraDuelEventAuditHarness.CreateActor("Lilla2", isMale: false);
        EraDuelEventAuditHarness.RunDuelEvent(99674, "bonus_tails", owner2, MakeScopes(owner2, opp, null, twin2),
            new Dictionary<string, List<string>> { ["duelCounters"] = new List<string> { "5" } })
            .AssertSucceeded("EraDuel_99674_bonus_tails (Male, die=5 freepass)");

        // Female owner, die 6 -> Free Pass female fallback
        var femOwner = EraDuelEventAuditHarness.CreateActor("FemOwner", isMale: false);
        var twin3 = EraDuelEventAuditHarness.CreateActor("Kisikil3", isMale: false);
        EraDuelEventAuditHarness.RunDuelEvent(99674, "bonus_tails", femOwner, MakeScopes(femOwner, opp, null, twin3),
            new Dictionary<string, List<string>> { ["duelCounters"] = new List<string> { "6" } })
            .AssertSucceeded("EraDuel_99674_bonus_tails (Female, die=6 freepass)");

        // Two-twin sharedGroupOpening fan-out
        var fanOwner = EraDuelEventAuditHarness.CreateActor("FanOwner", isMale: true);
        var ki = EraDuelEventAuditHarness.CreateActor("FanKisikil", isMale: false);
        var lil = EraDuelEventAuditHarness.CreateActor("FanLilla", isMale: false);
        EraDuelEventAuditHarness.RunDuelEvent(99674, "bonus_tails", fanOwner, MakeScopes(fanOwner, opp, null, ki, lil),
            new Dictionary<string, List<string>> { ["duelCounters"] = new List<string> { "5" } })
            .AssertSucceeded("EraDuel_99674_bonus_tails (2-twin fan-out)");
    }

    // =========================================================================
    // PART 3: Lua Trigger Scenarios (OcgDuel -> Stage.Notify)
    // =========================================================================

    [Test]
    public void Lua_59645_And_59646_Tip_FiresAtOpponentBattlePhaseStart()
    {
        bool p1EnteredBp = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(WrapLua(@"
Debug.AddCard(59645,0,0,LOCATION_SZONE,0,POS_FACEUP)
Debug.AddCard(59646,0,0,LOCATION_SZONE,1,POS_FACEUP)
Debug.AddCard(36326160,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(73810864,1,1,LOCATION_DECK,0,POS_FACEDOWN)
"), (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (p.Player == 0) return p.EndPhase();
                if (!p1EnteredBp && p.CanBattlePhase)
                {
                    p1EnteredBp = true;
                    return p.BattlePhase();
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand) return null;
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int i45 = EraDuelEventAuditHarness.FindAct(p, 59645);
                if (i45 >= 0) return p.Chain(i45);
                int i46 = EraDuelEventAuditHarness.FindAct(p, 59646);
                if (i46 >= 0) return p.Chain(i46);
                return p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59645:tip", out var h45),
            "59645 should fire duel:59645:tip; hits=" + string.Join(",", hits.Select(h => h.Id)));
        Assert.AreEqual(59645, h45.Doer);
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59646:tip", out var h46),
            "59646 should fire duel:59646:tip; hits=" + string.Join(",", hits.Select(h => h.Id)));
        Assert.AreEqual(59646, h46.Doer);
    }

    [Test]
    public void Lua_59647_Summon_Phantom_DestroyOpen_And_DestroyClose()
    {
        bool attacked = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(WrapLua(@"
Debug.AddCard(59645,0,0,LOCATION_SZONE,0,POS_FACEUP)
Debug.AddCard(59646,0,0,LOCATION_SZONE,1,POS_FACEUP)
Debug.AddCard(59647,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(36326160,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(73810864,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(79695,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(79696,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(79697,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(99696,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(99697,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(36326160,0,0,LOCATION_DECK,0,POS_FACEDOWN)
"), (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int act = EraDuelEventAuditHarness.FindAct(p, 59647);
                if (act >= 0) return p.Activate(act);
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
                return p.Main2();
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int idx = EraDuelEventAuditHarness.FindAct(p, 159647);
                if (idx < 0) idx = EraDuelEventAuditHarness.FindAct(p, 59647);
                return idx >= 0 ? p.Chain(idx) : p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59647:summon", out var hs),
            "59647 should fire duel:59647:summon; hits=" + string.Join(",", hits.Select(h => h.Id)));
        Assert.AreEqual(159647, hs.FirstTarget);
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59647:phantom", out var hp),
            "159647 direct attack should fire duel:59647:phantom");
        Assert.AreEqual(400, hp.Counters);
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59647:destroy_open", out _),
            "159647 destroy should fire duel:59647:destroy_open");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59647:destroy_close", out _),
            "159647 destroy should fire duel:59647:destroy_close");
    }

    [Test]
    public void Lua_79695_Fee_And_ChannelEndPhase_Kisikil_Lilla_Captive()
    {
        bool p1Attacked = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(WrapLua(@"
Debug.AddCard(79695,0,0,LOCATION_SZONE,5,POS_FACEUP)
Debug.AddCard(59645,0,0,LOCATION_SZONE,0,POS_FACEUP)
Debug.AddCard(59646,0,0,LOCATION_SZONE,1,POS_FACEUP)
Debug.AddCard(14558127,1,0,LOCATION_SZONE,2,POS_FACEUP)
Debug.AddCard(36326160,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(36326160,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(73810864,1,1,LOCATION_DECK,0,POS_FACEDOWN)
"), (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (p.Player == 0) return p.EndPhase();
                if (!p1Attacked && p.CanBattlePhase) return p.BattlePhase();
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!p1Attacked && p.Attackers.Count > 0)
                {
                    p1Attacked = true;
                    return p.Attack(0);
                }
                return p.Main2();
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79695:channel_kisikil", out var hk),
            "79695 End Phase should fire duel:79695:channel_kisikil; hits=" + string.Join(",", hits.Select(h => h.Id)));
        Assert.AreEqual(59645, hk.FirstTarget);
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79695:channel_lilla", out var hl),
            "79695 End Phase should fire duel:79695:channel_lilla");
        Assert.AreEqual(59646, hl.FirstTarget);
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79695:channel_captive", out var hc),
            "79695 End Phase should fire duel:79695:channel_captive");
        Assert.AreEqual(14558127, hc.FirstTarget);
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79695:fee", out _),
            "79695 should fire duel:79695:fee on opponent direct attack");
    }

    [Test]
    public void Lua_79696_Price_And_GYFee()
    {
        bool usedPrice = false;
        bool p1Attacked = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(WrapLua(@"
Debug.AddCard(79696,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(73810864,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(36326160,1,1,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(36326160,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(73810864,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(73810864,1,1,LOCATION_DECK,0,POS_FACEDOWN)
"), (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (p.Player == 0)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 79696);
                    if (act >= 0 && !usedPrice) { usedPrice = true; return p.Activate(act); }
                    return p.EndPhase();
                }
                if (!p1Attacked && p.CanBattlePhase) return p.BattlePhase();
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!p1Attacked && p.Attackers.Count > 0) { p1Attacked = true; return p.Attack(0); }
                return p.Main2();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79696:price", out _),
            "79696 should fire duel:79696:price; hits=" + string.Join(",", hits.Select(h => h.Id)));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79695:fee", out _),
            "79696 in GY should fire duel:79695:fee on opponent direct attack");
    }

    [Test]
    public void Lua_79697_Abduct_And_Dump()
    {
        // A) Abduct from hand
        var (_, abductHits) = EraDuelEventAuditHarness.RunLuaScenario(WrapLua(@"
Debug.AddCard(79697,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(14558127,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
"), (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int act = EraDuelEventAuditHarness.FindAct(p, 79697);
                if (act >= 0) return p.Activate(act);
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(abductHits, "duel:79697:abduct", out var ha),
            "79697 should fire duel:79697:abduct; hits=" + string.Join(",", abductHits.Select(h => h.Id)));
        Assert.AreEqual(14558127, ha.FirstTarget);

        // B) Dump from GY during P0 End Phase
        bool ended = false;
        var (_, dumpHits) = EraDuelEventAuditHarness.RunLuaScenario(WrapLua(@"
Debug.AddCard(79697,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(14558127,1,0,LOCATION_SZONE,0,POS_FACEUP)
Debug.AddCard(36326160,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(73810864,1,1,LOCATION_DECK,0,POS_FACEDOWN)
"), (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (p.Player == 0 && !ended) { ended = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int act = EraDuelEventAuditHarness.FindAct(p, 79697);
                return act >= 0 ? p.Chain(act) : p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(dumpHits, "duel:79697:dump", out var hd),
            "79697 End Phase GY effect should fire duel:79697:dump; hits=" + string.Join(",", dumpHits.Select(h => h.Id)));
        Assert.AreEqual(14558127, hd.FirstTarget);
        Assert.AreEqual(1800, hd.Counters);
    }

    [Test]
    public void Lua_99696_Trojan_And_99697_Tempt()
    {
        // A) 99696 Death★Troy triggered on battle damage from opponent direct attack (activated from hand via 79695)
        bool p1Attacked = false;
        var (_, trojanHits) = EraDuelEventAuditHarness.RunLuaScenario(WrapLua(@"
Debug.AddCard(79695,0,0,LOCATION_SZONE,5,POS_FACEUP)
Debug.AddCard(99696,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(36326160,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(36326160,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(73810864,1,1,LOCATION_DECK,0,POS_FACEDOWN)
"), (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (p.Player == 0) return p.EndPhase();
                if (!p1Attacked && p.CanBattlePhase) return p.BattlePhase();
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!p1Attacked && p.Attackers.Count > 0) { p1Attacked = true; return p.Attack(0); }
                return p.Main2();
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int act = EraDuelEventAuditHarness.FindAct(p, 99696);
                return act >= 0 ? p.Chain(act) : p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(trojanHits, "duel:99696:trojan", out _),
            "99696 should fire duel:99696:trojan on direct attack battle damage; hits=" + string.Join(",", trojanHits.Select(h => h.Id)));

        // B) 99697 Temptation activated from hand via 79695
        var (_, temptHits) = EraDuelEventAuditHarness.RunLuaScenario(WrapLua(@"
Debug.AddCard(79695,0,0,LOCATION_SZONE,5,POS_FACEUP)
Debug.AddCard(99697,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(14558127,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
"), (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int act = EraDuelEventAuditHarness.FindAct(p, 99697);
                if (act >= 0) return p.Activate(act);
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(temptHits, "duel:99697:tempt", out var ht),
            "99697 should fire duel:99697:tempt; hits=" + string.Join(",", temptHits.Select(h => h.Id)));
        Assert.AreEqual(14558127, ht.FirstTarget);
    }

    [Test]
    public void Lua_99674_DoubleUpChallenge_FiresBonusHeadsOrTails()
    {
        bool used99674 = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(WrapLua(@"
Debug.AddCard(59663,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(59664,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(99674,0,0,LOCATION_SZONE,0,POS_FACEDOWN)
", "local t99=Duel.GetFieldCard(0,LOCATION_SZONE,0)\nt99:SetStatus(STATUS_SET_TURN,false)"), (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int act = EraDuelEventAuditHarness.FindAct(p, 99674);
                if (act >= 0 && !used99674) { used99674 = true; return p.Activate(act); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(used99674, "99674 Double Up★Challenge should activate");
        var hit = hits.FirstOrDefault(h => h.Id == "duel:99674:bonus_heads" || h.Id == "duel:99674:bonus_tails");
        Assert.IsNotNull(hit.Id, "99674 should fire bonus_heads or bonus_tails; hits=" + string.Join(",", hits.Select(h => h.Id)));
        Assert.That(hit.Counters, Is.InRange(1, 6), "99674 duelCounters should carry die result 1..6");
        Assert.GreaterOrEqual(hit.TargetCount, 1, "99674 should pass selected twin(s) as duelTargets");
    }
}
