using System;
using System.Collections.Generic;
using System.Linq;
using MistEra.Duels.Ocg;
using NUnit.Framework;

/// <summary>
/// End-to-end EditMode audit tests for EraYou (28 events), EraWombPrison (16 events),
/// and EraSuccubusGirl (15 events) — 59 events total:
/// 1) Real EventInstance + COM execution via EraDuelEventAuditHarness.RunDuelEvent(...)
///    covering all 59 events across gender/branch/fallback paths and eligibility gates.
/// 2) Live OcgDuel Lua scenarios via EraDuelEventAuditHarness.RunLuaScenario(...)
///    verifying Stage.Notify("duel:&lt;id&gt;:&lt;trigger&gt;", ...) emission and COM polarity.
/// </summary>
public class EraAudit_YouWombSuccubusChecks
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

    static string WrapLua(string bodyLua, string preReloadLua = null, string postReloadLua = null)
    {
        var sb = new System.Text.StringBuilder("EraGenderTable={");
        int[] females = {
            38033121, 56132807, 7198399, 34318086,
            59450, 59451, 59452,
            59850, 59851, 59852, 59853, 59854, 99625
        };
        foreach (int id in females) sb.Append('[').Append(id).Append("]=1,");
        sb.Append("[46986414]=2,}\nEraCharacterTable={");
        foreach (int id in OcgLibrary.AllCharacterCardIds()) sb.Append('[').Append(id).Append("]=true,");
        sb.Append("}\n");
        if (!string.IsNullOrEmpty(preReloadLua)) sb.Append(preReloadLua).Append('\n');
        sb.Append("Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)\n");
        sb.Append("Debug.SetPlayerInfo(0,8000,0,0)\n");
        sb.Append("Debug.SetPlayerInfo(1,8000,0,0)\n");
        sb.Append(bodyLua);
        sb.Append("\nDebug.ReloadFieldEnd()\n");
        if (!string.IsNullOrEmpty(postReloadLua)) sb.Append(postReloadLua).Append('\n');
        sb.Append("if Era and Era.InstallMaterialEvents then Era.InstallMaterialEvents() end\n");
        return sb.ToString();
    }

    // =========================================================================
    // PART 1: EraYou — All 28 Events
    // =========================================================================

    [Test]
    public void You_79880_79881_79882_All4Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("YouOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("YouOpp", isMale: false);
        var target = EraDuelEventAuditHarness.CreateActor("YouTarget", isMale: false);

        EraDuelEventAuditHarness.RunDuelEvent(79880, "caress", target, MakeScopes(owner, opp, null, target))
            .AssertSucceeded("EraDuel_79880_caress");

        EraDuelEventAuditHarness.RunDuelEvent(79880, "caress_bonus", target, MakeScopes(owner, opp, null, target),
            Append(("skipOpening", "0")))
            .AssertSucceeded("EraDuel_79880_caress_bonus_open");
        EraDuelEventAuditHarness.RunDuelEvent(79880, "caress_bonus", target, MakeScopes(owner, opp, null, target),
            Append(("skipOpening", "1")))
            .AssertSucceeded("EraDuel_79880_caress_bonus_skip");

        EraDuelEventAuditHarness.RunDuelEvent(79881, "entry", owner, MakeScopes(owner, opp),
            Append(("duelCounters", "0")))
            .AssertSucceeded("EraDuel_79881_entry_base");
        EraDuelEventAuditHarness.RunDuelEvent(79881, "entry", owner, MakeScopes(owner, opp),
            Append(("duelCounters", "1")))
            .AssertSucceeded("EraDuel_79881_entry_bonus");

        foreach (string branch in new[] { "resist", "riveted", "masturbate", "throat" })
        {
            EraDuelEventAuditHarness.RunDuelEvent(79882, "react", opp, MakeScopes(owner, opp),
                Append(("youReactBranch", branch)))
                .AssertSucceeded($"EraDuel_79882_react({branch})");
        }
    }

    [Test]
    public void You_79883_NoTargetAndMatches_All4Events_Succeed()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("MatchOwnerM", isMale: true);
        var femOwner = EraDuelEventAuditHarness.CreateActor("MatchOwnerF", isMale: false);
        var femOpp = EraDuelEventAuditHarness.CreateActor("MatchOppF", isMale: false);
        var maleOpp = EraDuelEventAuditHarness.CreateActor("MatchOppM", isMale: true);
        var futaOpp = EraDuelEventAuditHarness.CreateActor("MatchOppFuta", isMale: false, futanari: true);

        EraDuelEventAuditHarness.RunDuelEvent(79883, "no_target", maleOwner, MakeScopes(maleOwner, null))
            .AssertSucceeded("EraDuel_79883_no_target");

        // Male owner vs Female opp exercises com_sex_P_cowgirl (with autoUndress:true)
        EraDuelEventAuditHarness.RunDuelEvent(79883, "match_female", maleOwner, MakeScopes(maleOwner, femOpp))
            .AssertSucceeded("EraDuel_79883_match_female_maleOwner");

        // Female owner vs Female opp exercises com_sex_eraduel_paired_caress fallback
        EraDuelEventAuditHarness.RunDuelEvent(79883, "match_female", femOwner, MakeScopes(femOwner, femOpp))
            .AssertSucceeded("EraDuel_79883_match_female_femOwner");

        // Male owner vs Male opp exercises com_sex_P_doggy_A (with autoUndress:true)
        EraDuelEventAuditHarness.RunDuelEvent(79883, "match_male", maleOwner, MakeScopes(maleOwner, maleOpp))
            .AssertSucceeded("EraDuel_79883_match_male");

        // Male owner vs Futanari opp exercises com_sex_P_doggy_A (with autoUndress:true)
        EraDuelEventAuditHarness.RunDuelEvent(79883, "match_futa", maleOwner, MakeScopes(maleOwner, futaOpp))
            .AssertSucceeded("EraDuel_79883_match_futa");
    }

    [Test]
    public void You_139547_139548_139549_All20Events_Succeed()
    {
        var maleVictim = EraDuelEventAuditHarness.CreateActor("YouganVictimM", isMale: true);
        var femVictim = EraDuelEventAuditHarness.CreateActor("YouganVictimF", isMale: false);
        var opp = EraDuelEventAuditHarness.CreateActor("YouganOpp", isMale: false);

        // 7 narration-only events
        foreach (var (cardId, trig, victim) in new[]
        {
            (139547, "imprison_f", femVictim),
            (139547, "imprison_m", maleVictim),
            (139547, "atk_golem", maleVictim),
            (139548, "atk_arm", maleVictim),
            (139549, "atk_foot", maleVictim),
            (139548, "end_arm", maleVictim),
            (139549, "end_foot", maleVictim),
        })
        {
            EraDuelEventAuditHarness.RunDuelEvent(cardId, trig, victim, MakeScopes(victim, opp))
                .AssertSucceeded($"EraDuel_{cardId}_{trig}");
        }

        // 6 male-victim AP events
        foreach (string trig in new[] { "kiss_m", "handjob", "blowjob", "sex_m", "anal_m", "finish_m" })
        {
            EraDuelEventAuditHarness.RunDuelEvent(139547, trig, maleVictim, MakeScopes(maleVictim, opp))
                .AssertSucceeded($"EraDuel_139547_{trig}");
        }

        // 7 female-victim AP events
        foreach (string trig in new[] { "kiss_f", "breast_suck", "fingering", "cunnilingus", "tribadism", "rimming", "finish_f" })
        {
            EraDuelEventAuditHarness.RunDuelEvent(139547, trig, femVictim, MakeScopes(femVictim, opp))
                .AssertSucceeded($"EraDuel_139547_{trig}");
        }
    }

    // =========================================================================
    // PART 2: EraWombPrison — All 16 Events
    // =========================================================================

    [Test]
    public void WombPrison_59450_Kantai_All7Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("WpOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("WpOpp", isMale: false);
        var target = EraDuelEventAuditHarness.CreateActor("WpTarget", isMale: false);
        var futaTarget = EraDuelEventAuditHarness.CreateActor("WpFuta", isMale: false, futanari: true);

        // kantai_start (theme first & non-theme revisit)
        EraDuelEventAuditHarness.RunDuelEvent(59450, "kantai_start", target, MakeScopes(owner, opp, null, target),
            Append(("duelCounters", "201")))
            .AssertSucceeded("EraDuel_59450_kantai_start_theme");
        EraDuelEventAuditHarness.RunDuelEvent(59450, "kantai_start", target, MakeScopes(owner, opp, null, target),
            Append(("duelCounters", "210")))
            .AssertSucceeded("EraDuel_59450_kantai_start_revisit");

        // kantai_tick (theme remain 1, female remain 2, futa remain 1)
        EraDuelEventAuditHarness.RunDuelEvent(59450, "kantai_tick", target, MakeScopes(owner, opp, null, target),
            Append(("duelCounters", "11")))
            .AssertSucceeded("EraDuel_59450_kantai_tick_theme");
        EraDuelEventAuditHarness.RunDuelEvent(59450, "kantai_tick", target, MakeScopes(owner, opp, null, target),
            Append(("duelCounters", "20")))
            .AssertSucceeded("EraDuel_59450_kantai_tick_female");
        EraDuelEventAuditHarness.RunDuelEvent(59450, "kantai_tick", futaTarget, MakeScopes(owner, opp, null, futaTarget),
            Append(("duelCounters", "10")))
            .AssertSucceeded("EraDuel_59450_kantai_tick_futa");

        // kantai_complete (theme & non-theme)
        EraDuelEventAuditHarness.RunDuelEvent(59450, "kantai_complete", target, MakeScopes(owner, opp, null, target),
            Append(("duelCounters", "1")))
            .AssertSucceeded("EraDuel_59450_kantai_complete_theme");
        EraDuelEventAuditHarness.RunDuelEvent(59450, "kantai_complete", target, MakeScopes(owner, opp, null, target),
            Append(("duelCounters", "0")))
            .AssertSucceeded("EraDuel_59450_kantai_complete_other");

        // kantai_birth (age 1, 2, 3)
        foreach (string counters in new[] { "10", "21", "30" })
        {
            EraDuelEventAuditHarness.RunDuelEvent(59450, "kantai_birth", target, MakeScopes(owner, opp, null, target),
                Append(("duelCounters", counters)))
                .AssertSucceeded($"EraDuel_59450_kantai_birth({counters})");
        }

        // kantai_emergency & kantai_cancel
        EraDuelEventAuditHarness.RunDuelEvent(59450, "kantai_emergency", target, MakeScopes(owner, opp, null, target),
            Append(("duelCounters", "1")))
            .AssertSucceeded("EraDuel_59450_kantai_emergency");
        EraDuelEventAuditHarness.RunDuelEvent(59450, "kantai_cancel", target, MakeScopes(owner, opp, null, target),
            Append(("duelCounters", "0")))
            .AssertSucceeded("EraDuel_59450_kantai_cancel");

        // kantai_fail (theme & non-theme)
        EraDuelEventAuditHarness.RunDuelEvent(59450, "kantai_fail", target, MakeScopes(owner, opp, null, target),
            Append(("duelCounters", "21")))
            .AssertSucceeded("EraDuel_59450_kantai_fail_theme");
        EraDuelEventAuditHarness.RunDuelEvent(59450, "kantai_fail", target, MakeScopes(owner, opp, null, target),
            Append(("duelCounters", "10")))
            .AssertSucceeded("EraDuel_59450_kantai_fail_other");
    }

    [Test]
    public void WombPrison_179450_59451_99452_All9Events_Succeed()
    {
        var femOwner = EraDuelEventAuditHarness.CreateActor("WpPlayerF", isMale: false);
        var opp = EraDuelEventAuditHarness.CreateActor("WpOpp", isMale: true);
        var target = EraDuelEventAuditHarness.CreateActor("WpMonsterF", isMale: false);

        // 179450 player_start (src 59451, src 79450)
        EraDuelEventAuditHarness.RunDuelEvent(179450, "player_start", femOwner, MakeScopes(femOwner, opp),
            Append(("duelCounters", "102")))
            .AssertSucceeded("EraDuel_179450_player_start_59451");
        EraDuelEventAuditHarness.RunDuelEvent(179450, "player_start", femOwner, MakeScopes(femOwner, opp),
            Append(("duelCounters", "311")))
            .AssertSucceeded("EraDuel_179450_player_start_79450");

        // 179450 player_tick (comp 0 rem 1, comp 2 rem 0)
        EraDuelEventAuditHarness.RunDuelEvent(179450, "player_tick", femOwner, MakeScopes(femOwner, opp),
            Append(("duelCounters", "1")))
            .AssertSucceeded("EraDuel_179450_player_tick_01");
        EraDuelEventAuditHarness.RunDuelEvent(179450, "player_tick", femOwner, MakeScopes(femOwner, opp),
            Append(("duelCounters", "20")))
            .AssertSucceeded("EraDuel_179450_player_tick_20");

        // 179450 player_complete & player_cancel
        EraDuelEventAuditHarness.RunDuelEvent(179450, "player_complete", femOwner, MakeScopes(femOwner, opp),
            Append(("duelCounters", "1")))
            .AssertSucceeded("EraDuel_179450_player_complete");
        EraDuelEventAuditHarness.RunDuelEvent(179450, "player_cancel", femOwner, MakeScopes(femOwner, opp),
            Append(("duelCounters", "0")))
            .AssertSucceeded("EraDuel_179450_player_cancel");

        // 179450 player_birth (age 1, 2, 3)
        foreach (string age in new[] { "1", "2", "3" })
        {
            EraDuelEventAuditHarness.RunDuelEvent(179450, "player_birth", femOwner, MakeScopes(femOwner, opp),
                Append(("duelCounters", age)))
                .AssertSucceeded($"EraDuel_179450_player_birth({age})");
        }

        // 59451 kiss_player & kiss_monster
        EraDuelEventAuditHarness.RunDuelEvent(59451, "kiss_player", femOwner, MakeScopes(femOwner, opp))
            .AssertSucceeded("EraDuel_59451_kiss_player");
        EraDuelEventAuditHarness.RunDuelEvent(59451, "kiss_monster", target, MakeScopes(femOwner, opp, null, target))
            .AssertSucceeded("EraDuel_59451_kiss_monster");

        // 99452 player_damaged & player_defeated
        EraDuelEventAuditHarness.RunDuelEvent(99452, "player_damaged", femOwner, MakeScopes(femOwner, opp),
            Append(("duelCounters", "2000")))
            .AssertSucceeded("EraDuel_99452_player_damaged");
        EraDuelEventAuditHarness.RunDuelEvent(99452, "player_defeated", femOwner, MakeScopes(femOwner, opp),
            Append(("duelCounters", "2000")))
            .AssertSucceeded("EraDuel_99452_player_defeated");
    }

    // =========================================================================
    // PART 3: EraSuccubusGirl — All 15 Events
    // =========================================================================

    [Test]
    public void SuccubusGirl_SpellsAndTraps_All9Events_Succeed()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("SgOwnerM", isMale: true);
        var femOwner = EraDuelEventAuditHarness.CreateActor("SgOwnerF", isMale: false);
        var opp = EraDuelEventAuditHarness.CreateActor("SgOpp", isMale: false);
        var girl = EraDuelEventAuditHarness.CreateActor("SgGirl", isMale: false);

        // 79900 bedroom (full & short)
        EraDuelEventAuditHarness.RunDuelEvent(79900, "bedroom", girl, MakeScopes(maleOwner, opp, girl, girl),
            Append(("duelCounters", "0"), ("sgIsDmg", "1"), ("sgLove", "1"), ("sgDesire", "high")))
            .AssertSucceeded("EraDuel_79900_bedroom_full");
        EraDuelEventAuditHarness.RunDuelEvent(79900, "bedroom", girl, MakeScopes(maleOwner, opp, girl, girl),
            Append(("duelCounters", "2"), ("sgIsDmg", "0")))
            .AssertSucceeded("EraDuel_79900_bedroom_short");

        // 79901 pink_curtain (full & short)
        EraDuelEventAuditHarness.RunDuelEvent(79901, "pink_curtain", girl, MakeScopes(maleOwner, opp, girl, girl),
            Append(("duelCounters", "0"), ("sgIsDmg", "1"), ("sgLove", "0"), ("sgDesire", "low")))
            .AssertSucceeded("EraDuel_79901_pink_curtain_full");
        EraDuelEventAuditHarness.RunDuelEvent(79901, "pink_curtain", girl, MakeScopes(maleOwner, opp, girl, girl),
            Append(("duelCounters", "2"), ("sgIsDmg", "0")))
            .AssertSucceeded("EraDuel_79901_pink_curtain_short");

        // 79902 paizuri (1 girl DMG & 3 girls other)
        EraDuelEventAuditHarness.RunDuelEvent(79902, "paizuri", girl, MakeScopes(maleOwner, opp, girl, girl),
            Append(("duelCounters", "1"), ("sgIsDmg", "1")))
            .AssertSucceeded("EraDuel_79902_paizuri_1");
        EraDuelEventAuditHarness.RunDuelEvent(79902, "paizuri", girl, MakeScopes(maleOwner, opp, girl, girl),
            Append(("duelCounters", "3"), ("sgIsDmg", "0")))
            .AssertSucceeded("EraDuel_79902_paizuri_3");

        // 79903 blowjob (1 girl DMG & 4 girls other)
        EraDuelEventAuditHarness.RunDuelEvent(79903, "blowjob", girl, MakeScopes(maleOwner, opp, girl, girl),
            Append(("duelCounters", "1"), ("sgIsDmg", "1")))
            .AssertSucceeded("EraDuel_79903_blowjob_1");
        EraDuelEventAuditHarness.RunDuelEvent(79903, "blowjob", girl, MakeScopes(maleOwner, opp, girl, girl),
            Append(("duelCounters", "4"), ("sgIsDmg", "0")))
            .AssertSucceeded("EraDuel_79903_blowjob_4");

        // 79904 kisshame (DMG & other)
        EraDuelEventAuditHarness.RunDuelEvent(79904, "kisshame", girl, MakeScopes(maleOwner, opp, girl, girl),
            Append(("sgIsDmg", "1")))
            .AssertSucceeded("EraDuel_79904_kisshame_dmg");
        EraDuelEventAuditHarness.RunDuelEvent(79904, "kisshame", girl, MakeScopes(maleOwner, opp, girl, girl),
            Append(("sgIsDmg", "0")))
            .AssertSucceeded("EraDuel_79904_kisshame_oth");

        // 79905 expand (1 & 3)
        EraDuelEventAuditHarness.RunDuelEvent(79905, "expand", girl, MakeScopes(maleOwner, opp, girl, girl),
            Append(("duelCounters", "1"), ("sgIsDmg", "1")))
            .AssertSucceeded("EraDuel_79905_expand_1");
        EraDuelEventAuditHarness.RunDuelEvent(79905, "expand", girl, MakeScopes(maleOwner, opp, girl, girl),
            Append(("duelCounters", "3"), ("sgIsDmg", "0")))
            .AssertSucceeded("EraDuel_79905_expand_3");

        // 99625 pheromone (Male & Female owner)
        EraDuelEventAuditHarness.RunDuelEvent(99625, "pheromone", maleOwner, MakeScopes(maleOwner, opp))
            .AssertSucceeded("EraDuel_99625_pheromone_male");
        EraDuelEventAuditHarness.RunDuelEvent(99625, "pheromone", femOwner, MakeScopes(femOwner, opp))
            .AssertSucceeded("EraDuel_99625_pheromone_fem");

        // 99626 coffin_start & coffin_end
        EraDuelEventAuditHarness.RunDuelEvent(99626, "coffin_start", girl, MakeScopes(maleOwner, opp, girl, girl),
            Append(("sgIsDmg", "1")))
            .AssertSucceeded("EraDuel_99626_coffin_start_dmg");
        EraDuelEventAuditHarness.RunDuelEvent(99626, "coffin_start", girl, MakeScopes(maleOwner, opp, girl, girl),
            Append(("sgIsDmg", "0")))
            .AssertSucceeded("EraDuel_99626_coffin_start_oth");
        EraDuelEventAuditHarness.RunDuelEvent(99626, "coffin_end", maleOwner, MakeScopes(maleOwner, opp))
            .AssertSucceeded("EraDuel_99626_coffin_end");
    }

    [Test]
    public void SuccubusGirl_Fusions_All6Events_Succeed()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("SgFusOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("SgFusOpp", isMale: false);
        var girl = EraDuelEventAuditHarness.CreateActor("SgFusGirl", isMale: false);

        // 59850 price: all 4 sgPriceAct values (hand, oral, breast, cowgirl)
        foreach (string act in new[] { "0", "1", "2", "3" })
        {
            EraDuelEventAuditHarness.RunDuelEvent(59850, "price", girl, MakeScopes(maleOwner, opp, girl, girl),
                Append(("sgPriceAct", act)))
                .AssertSucceeded($"EraDuel_59850_price(act={act})");
        }

        // 59851..59854 price (exercise oral + cowgirl on each)
        foreach (int cardId in new[] { 59851, 59852, 59853, 59854 })
        {
            foreach (string act in new[] { "1", "3" })
            {
                EraDuelEventAuditHarness.RunDuelEvent(cardId, "price", girl, MakeScopes(maleOwner, opp, girl, girl),
                    Append(("sgPriceAct", act)))
                    .AssertSucceeded($"EraDuel_{cardId}_price(act={act})");
            }
        }

        // 59854 summon_magia
        EraDuelEventAuditHarness.RunDuelEvent(59854, "summon_magia", girl, MakeScopes(maleOwner, opp, girl, girl),
            Append(("sgMagiaPos1", "0"), ("sgMagiaPos2", "2"), ("sgMagiaPos3", "4")))
            .AssertSucceeded("EraDuel_59854_summon_magia");
    }

    [Test]
    public void YouWombSuccubus_EligibilityGates_RejectIneligibleActors()
    {
        var tempOwner = EraDuelEventAuditHarness.CreateActor("TempOwner", isMale: true, temporary: true);
        var tempOpp = EraDuelEventAuditHarness.CreateActor("TempOpp", isMale: false, temporary: true);
        var tempTarget = EraDuelEventAuditHarness.CreateActor("TempTarget", isMale: false, temporary: true);
        var femOwner = EraDuelEventAuditHarness.CreateActor("RealFemOwner", isMale: false);
        var realGirl = EraDuelEventAuditHarness.CreateActor("RealGirl", isMale: false);

        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(79880, "caress", tempTarget, MakeScopes(tempOwner, tempOpp, null, tempTarget)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(59450, "kantai_start", tempTarget, MakeScopes(tempOwner, tempOpp, null, tempTarget)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(79900, "bedroom", tempTarget, MakeScopes(tempOwner, tempOpp, tempTarget, tempTarget)).Started);

        // SuccubusGirl paired penis-requiring COMs must reject a Female owner without penis
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(79900, "bedroom", realGirl, MakeScopes(femOwner, tempOpp, realGirl, realGirl)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(79902, "paizuri", realGirl, MakeScopes(femOwner, tempOpp, realGirl, realGirl)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(59850, "price", realGirl, MakeScopes(femOwner, tempOpp, realGirl, realGirl)).Started);
    }

    // =========================================================================
    // PART 4: Live OcgDuel Lua Trigger Verification
    // =========================================================================

    [Test]
    public void Lua_You_79880_79881_79882_79883_TriggersFire()
    {
        // 79881 (entry with bonus -> spawns 9990 + adds 79882), equip 79882 to 9990,
        // activate 79880 (caress + caress_bonus on opp 38033121), activate 79883 (match_female),
        // then End Phase -> 79882 (react).
        string lua = WrapLua(@"
Debug.AddCard(79881,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(79880,0,0,LOCATION_HAND,1,POS_FACEDOWN)
Debug.AddCard(79883,0,0,LOCATION_HAND,2,POS_FACEDOWN)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
", preReloadLua: "EraDuelistCode={[0]=46986414,[1]=38033121}\nEraDuelistAttack={[0]=2500,[1]=1500}");

        bool did79881 = false, did79882 = false, did79880 = false, did79883 = false, ended = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!did79881) { int a = EraDuelEventAuditHarness.FindAct(p, 79881); if (a >= 0) { did79881 = true; return p.Activate(a); } }
                if (!did79882) { int a = EraDuelEventAuditHarness.FindAct(p, 79882); if (a >= 0) { did79882 = true; return p.Activate(a); } }
                if (!did79880) { int a = EraDuelEventAuditHarness.FindAct(p, 79880); if (a >= 0) { did79880 = true; return p.Activate(a); } }
                if (!did79883) { int a = EraDuelEventAuditHarness.FindAct(p, 79883); if (a >= 0) { did79883 = true; return p.Activate(a); } }
                if (!ended) { ended = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79881:entry", out _), "Expected duel:79881:entry");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79880:caress", out _), "Expected duel:79880:caress");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79880:caress_bonus", out _), "Expected duel:79880:caress_bonus");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79883:match_female", out _), "Expected duel:79883:match_female");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79882:react", out _), "Expected duel:79882:react");

        // 79883 no_target when opponent is dummy (EraDuelistCode[1]=0)
        string luaNoTarget = WrapLua(@"
Debug.AddCard(79883,0,0,LOCATION_HAND,0,POS_FACEDOWN)
", preReloadLua: "EraDuelistCode={[0]=46986414,[1]=0}");
        bool didNoTgt = false;
        var (_, hitsNoTgt) = EraDuelEventAuditHarness.RunLuaScenario(luaNoTarget, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!didNoTgt) { int a = EraDuelEventAuditHarness.FindAct(p, 79883); if (a >= 0) { didNoTgt = true; return p.Activate(a); } }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsNoTgt, "duel:79883:no_target", out _), "Expected duel:79883:no_target");
    }

    [Test]
    public void Lua_You_139547_139548_139549_TriggersFire()
    {
        // Maximum Summon 139547/139548/139549 via 39547 -> gives control to opponent (female duelist 38033121) -> imprison_f;
        // then player 0 activates 79883 (non-Yougan) -> opponent's 139547 triggers kiss_f!
        string lua = WrapLua(@"
Debug.AddCard(39547,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(79880,0,0,LOCATION_HAND,1,POS_FACEDOWN)
Debug.AddCard(79881,0,0,LOCATION_HAND,2,POS_FACEDOWN)
Debug.AddCard(79883,0,0,LOCATION_HAND,3,POS_FACEDOWN)
", preReloadLua: "EraDuelistCode={[0]=46986414,[1]=38033121}\nEraCardTable={[39547]=true,[79880]=true,[79881]=true,[79883]=true}");

        bool didMax = false, didSpell = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!didMax) { int a = EraDuelEventAuditHarness.FindAct(p, 39547); if (a >= 0) { didMax = true; return p.Activate(a); } }
                if (!didSpell) { int a = EraDuelEventAuditHarness.FindAct(p, 79883); if (a >= 0) { didSpell = true; return p.Activate(a); } }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
                return p.Activatable.Any(a => a.Forced) ? p.Chain(0) : p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:139547:imprison_f", out _), "Expected duel:139547:imprison_f");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:139547:kiss_f", out _), "Expected duel:139547:kiss_f");

        // 139548 & 139549 End Phase triggers (end_arm & end_foot)
        string luaEnd = WrapLua(@"
Debug.AddCard(139548,0,0,LOCATION_MZONE,0,POS_FACEUP_DEFENSE)
Debug.AddCard(139549,0,0,LOCATION_MZONE,1,POS_FACEUP_DEFENSE)
", preReloadLua: "EraDuelistCode={[0]=46986414,[1]=38033121}");
        bool ended = false;
        var (_, hitsEnd) = EraDuelEventAuditHarness.RunLuaScenario(luaEnd, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!ended) { ended = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
                return p.Activatable.Count > 0 ? p.Chain(0) : p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsEnd, "duel:139548:end_arm", out _), "Expected duel:139548:end_arm");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsEnd, "duel:139549:end_foot", out _), "Expected duel:139549:end_foot");
    }

    [Test]
    public void Lua_WombPrison_59450_59451_179450_99452_TriggersFire()
    {
        // 59451 discard -> kiss_monster + 59450:kantai_start on 38033121;
        // 79450 on player (female duelist 38033121, age=1) -> 179450:player_start -> next Standby -> player_tick, player_complete, player_birth!
        string lua = WrapLua(@"
Debug.AddCard(59451,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(79450,0,0,LOCATION_HAND,1,POS_FACEDOWN)
Debug.AddCard(38033121,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(59451,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(79450,0,0,LOCATION_DECK,1,POS_FACEDOWN)
Debug.AddCard(38033121,0,0,LOCATION_DECK,2,POS_FACEDOWN)
Debug.AddCard(46986414,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(46986414,1,1,LOCATION_DECK,1,POS_FACEDOWN)
", preReloadLua: "EraDuelistCode={[0]=38033121,[1]=46986414}");

        bool did59451 = false, did79450 = false;
        int endCount = 0;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!did59451) { int a = EraDuelEventAuditHarness.FindAct(p, 59451); if (a >= 0) { did59451 = true; return p.Activate(a); } }
                if (!did79450) { int a = EraDuelEventAuditHarness.FindAct(p, 79450); if (a >= 0) { did79450 = true; return p.Activate(a); } }
                if (endCount < 2) { endCount++; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.Option)
            {
                // 59451 has monster (opt 0) vs player (opt 1) -> pick 0 (monster) on first call,
                // 79450 has only player after 38033121 was banished -> pick 0 (age 1).
                return p.Choose(0);
            }
            if (p.Kind == OcgPromptKind.SelectChain)
                return p.Activatable.Any(a => a.Forced) ? p.Chain(0) : p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59451:kiss_monster", out _), "Expected duel:59451:kiss_monster");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59450:kantai_start", out _), "Expected duel:59450:kantai_start");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:179450:player_start", out _), "Expected duel:179450:player_start");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:179450:player_tick", out _), "Expected duel:179450:player_tick");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:179450:player_complete", out _), "Expected duel:179450:player_complete");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:179450:player_birth", out _), "Expected duel:179450:player_birth");

        // 99452 on opponent direct attack -> player_damaged
        string lua99452 = WrapLua(@"
Debug.AddCard(46986414,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(99452,1,1,LOCATION_SZONE,0,POS_FACEDOWN)
", preReloadLua: "EraDuelistCode={[0]=46986414,[1]=38033121}");
        bool enteredBattle = false, attacked = false;
        var (_, hits99452) = EraDuelEventAuditHarness.RunLuaScenario(lua99452, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!enteredBattle && p.CanBattlePhase) { enteredBattle = true; return p.BattlePhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!attacked && p.Attackers.Count > 0) { attacked = true; return p.Attack(0); }
                return p.EndPhase();
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int a = EraDuelEventAuditHarness.FindAct(p, 99452);
                if (a >= 0) return p.Chain(a);
                return p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits99452, "duel:99452:player_damaged", out _), "Expected duel:99452:player_damaged");
    }

    [Test]
    public void Lua_SuccubusGirl_79900_79901_79902_79903_79904_79905_TriggersFire()
    {
        // 79900 Ignition -> bedroom (SS 59850, creates 159850 in GY),
        // then 79902 (paizuri), 79903 (blowjob), 79904 (kisshame), 79905 (expand),
        // then End Phase -> 59850:price.
        string lua = WrapLua(@"
Debug.AddCard(79900,0,0,LOCATION_SZONE,5,POS_FACEUP)
Debug.AddCard(38033121,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(79902,0,0,LOCATION_HAND,1,POS_FACEDOWN)
Debug.AddCard(79903,0,0,LOCATION_HAND,2,POS_FACEDOWN)
Debug.AddCard(79904,0,0,LOCATION_HAND,3,POS_FACEDOWN)
Debug.AddCard(79905,0,0,LOCATION_HAND,4,POS_FACEDOWN)
Debug.AddCard(59850,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
", preReloadLua: "EraDuelistCode={[0]=46986414,[1]=38033121}");

        bool did79900 = false, did79902 = false, did79903 = false, did79904 = false, did79905 = false, ended = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!did79900) { int a = EraDuelEventAuditHarness.FindAct(p, 79900); if (a >= 0) { did79900 = true; return p.Activate(a); } }
                if (!did79902) { int a = EraDuelEventAuditHarness.FindAct(p, 79902); if (a >= 0) { did79902 = true; return p.Activate(a); } }
                if (!did79903) { int a = EraDuelEventAuditHarness.FindAct(p, 79903); if (a >= 0) { did79903 = true; return p.Activate(a); } }
                if (!did79904) { int a = EraDuelEventAuditHarness.FindAct(p, 79904); if (a >= 0) { did79904 = true; return p.Activate(a); } }
                if (!did79905) { int a = EraDuelEventAuditHarness.FindAct(p, 79905); if (a >= 0) { did79905 = true; return p.Activate(a); } }
                if (!ended) { ended = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.YesNo) return p.No();
            if (p.Kind == OcgPromptKind.SelectChain)
                return p.Activatable.Any(a => a.Forced) ? p.Chain(0) : p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79900:bedroom", out _), "Expected duel:79900:bedroom");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79902:paizuri", out _), "Expected duel:79902:paizuri");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79903:blowjob", out _), "Expected duel:79903:blowjob");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79904:kisshame", out _), "Expected duel:79904:kisshame");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79905:expand", out _), "Expected duel:79905:expand");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59850:price", out _), "Expected duel:59850:price");

        // 79901 pink_curtain
        string lua79901 = WrapLua(@"
Debug.AddCard(79901,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(38033121,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(59850,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
", preReloadLua: "EraDuelistCode={[0]=46986414,[1]=38033121}");
        bool did79901 = false;
        var (_, hits79901) = EraDuelEventAuditHarness.RunLuaScenario(lua79901, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!did79901) { int a = EraDuelEventAuditHarness.FindAct(p, 79901); if (a >= 0) { did79901 = true; return p.Activate(a); } }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits79901, "duel:79901:pink_curtain", out _), "Expected duel:79901:pink_curtain");
    }

    [Test]
    public void Lua_SuccubusGirl_99625_99626_59854_TriggersFire()
    {
        // 99625 from hand (empty MZone) -> End Phase -> pheromone
        string lua99625 = WrapLua(@"
Debug.AddCard(99625,0,0,LOCATION_HAND,0,POS_FACEDOWN)
", preReloadLua: "EraDuelistCode={[0]=46986414,[1]=38033121}");
        bool did99625 = false, ended1 = false;
        var (_, hits99625) = EraDuelEventAuditHarness.RunLuaScenario(lua99625, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!did99625) { int a = EraDuelEventAuditHarness.FindAct(p, 99625); if (a >= 0) { did99625 = true; return p.Activate(a); } }
                if (!ended1) { ended1 = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
                return p.Activatable.Count > 0 ? p.Chain(0) : p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits99625, "duel:99625:pheromone", out _), "Expected duel:99625:pheromone");

        // 99626 set in SZone + 59850 on field -> coffin_start -> End Phase -> coffin_end
        string lua99626 = WrapLua(@"
Debug.AddCard(59850,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.AddCard(99626,0,0,LOCATION_SZONE,0,POS_FACEDOWN)
", preReloadLua: "EraDuelistCode={[0]=46986414,[1]=38033121}");
        bool did99626 = false, ended2 = false;
        var (_, hits99626) = EraDuelEventAuditHarness.RunLuaScenario(lua99626, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!did99626) { int a = EraDuelEventAuditHarness.FindAct(p, 99626); if (a >= 0) { did99626 = true; return p.Activate(a); } }
                if (!ended2) { ended2 = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
                return p.Activatable.Count > 0 ? p.Chain(0) : p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        }, maxSteps: 200);
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits99626, "duel:99626:coffin_start", out _), "Expected duel:99626:coffin_start");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits99626, "duel:99626:coffin_end", out _), "Expected duel:99626:coffin_end");

        // 59854 Mistress of Succubus Magia: SpSummon proc -> summon_magia, then Ignition -> price
        string lua59854 = WrapLua(@"
Debug.AddCard(79900,0,0,LOCATION_SZONE,5,POS_FACEUP)
Debug.AddCard(59850,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.AddCard(59854,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
for i=0,9 do Debug.AddCard(159850,0,0,LOCATION_GRAVE,i,POS_FACEUP) end
", preReloadLua: "EraDuelistCode={[0]=46986414,[1]=38033121}");
        bool didSum = false, didPrice = false;
        var (_, hits59854) = EraDuelEventAuditHarness.RunLuaScenario(lua59854, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!didSum)
                {
                    int sp = EraDuelEventAuditHarness.FindSpSummon(p, 59854);
                    if (sp >= 0) { didSum = true; return p.SpSummon(sp); }
                }
                if (!didPrice)
                {
                    int a = EraDuelEventAuditHarness.FindAct(p, 59854);
                    if (a >= 0) { didPrice = true; return p.Activate(a); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.YesNo) return p.No();
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits59854, "duel:59854:summon_magia", out _), "Expected duel:59854:summon_magia");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits59854, "duel:59854:price", out _), "Expected duel:59854:price");
    }
}
