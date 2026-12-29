using System;
using System.Collections.Generic;
using System.Linq;
using MistEra.Duels.Ocg;
using NUnit.Framework;

/// <summary>
/// End-to-end EditMode audit tests for 5 ERA duel event packs (38 events total):
/// 1) EraGrayLoveDoll (10 events)
/// 2) EraFallenNekroz (9 events)
/// 3) EraPredictionPrincess (8 events)
/// 4) EraGroomRitualBeast (6 events)
/// 5) EraCorruptedMercenary (5 events)
/// Covers both real EventInstance + COM execution via EraDuelEventAuditHarness.RunDuelEvent(...)
/// and live OcgDuel Lua trigger emission + COM polarity via EraDuelEventAuditHarness.RunLuaScenario(...).
/// </summary>
public class EraAudit_DollNekrozPredictionRitualMercenaryChecks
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
            38033121, 8006, 8007, 55551, 55552,
            39950, 39951, 59520, 59521, 59522, 59523, 59524, 59525, 59526,
            59670, 59671, 59672, 59673, 59674, 59675, 59676, 59677, 59678
        };
        foreach (int id in females) sb.Append('[').Append(id).Append("]=1,");
        int[] males = { 46986414, 39620, 39621, 39622, 39623, 39624 };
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
    // PART 1: EraGrayLoveDoll — All 10 Events + Eligibility + Lua
    // =========================================================================

    [Test]
    public void GrayLoveDoll_All10Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("GldOwner", isMale: false);
        var opp = EraDuelEventAuditHarness.CreateActor("GldOpp", isMale: false);
        var target = EraDuelEventAuditHarness.CreateActor("GldTarget", isMale: false);

        // Owner-scoped triggers
        foreach (var (cardId, trig) in new[]
        {
            (8006, "gen_master"),
            (8006, "caress_master"),
            (8007, "caress_master"),
            (55551, "caress_master")
        })
        {
            EraDuelEventAuditHarness.RunDuelEvent(cardId, trig, owner, MakeScopes(owner, opp, null, target))
                .AssertSucceeded($"EraDuel_{cardId}_{trig}");
        }

        // Target-scoped triggers (including pseudo-birth egg chains & negate_barrier)
        foreach (var (cardId, trig) in new[]
        {
            (8006, "caress_target"),
            (8007, "egg"),
            (8007, "caress_target"),
            (55551, "caress_target"),
            (55552, "egg"),
            (55552, "negate_barrier")
        })
        {
            EraDuelEventAuditHarness.RunDuelEvent(cardId, trig, target, MakeScopes(owner, opp, null, target))
                .AssertSucceeded($"EraDuel_{cardId}_{trig}");
        }
    }

    [Test]
    public void GrayLoveDoll_EligibilityGates_RejectTempActors()
    {
        var tempOwner = EraDuelEventAuditHarness.CreateActor("GldTempOwner", isMale: false, temporary: true);
        var tempOpp = EraDuelEventAuditHarness.CreateActor("GldTempOpp", isMale: false, temporary: true);
        var tempTarget = EraDuelEventAuditHarness.CreateActor("GldTempTarget", isMale: false, temporary: true);

        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(8006, "gen_master", tempOwner, MakeScopes(tempOwner, tempOpp, null, tempTarget)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(8007, "egg", tempTarget, MakeScopes(tempOwner, tempOpp, null, tempTarget)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(55552, "negate_barrier", tempTarget, MakeScopes(tempOwner, tempOpp, null, tempTarget)).Started);
    }

    [Test]
    public void Lua_GrayLoveDoll_8007_Egg_And_55552_NegateBarrier_Fire()
    {
        // 8007 Normal Summon -> searches 31056 from Deck -> emits duel:8007:egg
        string luaEgg = WrapLua(@"
Debug.AddCard(8007,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(31056,0,0,LOCATION_DECK,0,POS_FACEDOWN)
");
        bool summoned = false;
        var (_, hitsEgg) = EraDuelEventAuditHarness.RunLuaScenario(luaEgg, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!summoned && p.Summonable.Count > 0)
                {
                    summoned = true;
                    return p.Summon(0);
                }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsEgg, "duel:8007:egg", out _), "Expected duel:8007:egg");

        // 55552 on P0 field, 8006 in P0 Deck, P1 activates 79723 (clean ERA Spell) -> 55552 chains -> duel:55552:negate_barrier
        string luaNeg = @"EraGenderTable={[8006]=1,[55552]=1}
EraCharacterTable={}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(55552,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.AddCard(8006,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(79723,1,1,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(46986414,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        bool endedP0 = false;
        bool p1Activated = false;
        var (_, hitsNeg) = EraDuelEventAuditHarness.RunLuaScenario(luaNeg, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (p.Player == 0 && !endedP0) { endedP0 = true; return p.EndPhase(); }
                if (p.Player == 1 && !p1Activated)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 79723);
                    if (act >= 0) { p1Activated = true; return p.Activate(act); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int act = EraDuelEventAuditHarness.FindAct(p, 55552);
                return act >= 0 ? p.Chain(act) : p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsNeg, "duel:55552:negate_barrier", out _), "Expected duel:55552:negate_barrier");
    }

    // =========================================================================
    // PART 2: EraFallenNekroz — All 9 Events + Branch Fixes + Eligibility + Lua
    // =========================================================================

    [Test]
    public void FallenNekroz_All9Events_AndBranches_Succeed()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("FnekMaleOwner", isMale: true);
        var femOwner = EraDuelEventAuditHarness.CreateActor("FnekFemOwner", isMale: false);
        var opp = EraDuelEventAuditHarness.CreateActor("FnekOpp", isMale: false);
        var target = EraDuelEventAuditHarness.CreateActor("FnekTarget", isMale: false);

        // Straightforward solo events
        foreach (var (cardId, trig) in new[]
        {
            (39952, "equip"),
            (39953, "equip"),
            (39953, "prayer"),
            (39954, "equip"),
            (39954, "copy"),
            (39956, "equip")
        })
        {
            EraDuelEventAuditHarness.RunDuelEvent(cardId, trig, target, MakeScopes(maleOwner, opp, null, target))
                .AssertSucceeded($"EraDuel_{cardId}_{trig}");
        }

        // 39955:equip — verify all 3 desire bands (self_chara_conditions fix) produce distinct narration
        var rLow = EraDuelEventAuditHarness.RunDuelEvent(39955, "equip", target, MakeScopes(maleOwner, opp, null, target),
            Append(("fallenNekrozDesireBand", "low")));
        rLow.AssertSucceeded("EraDuel_39955_equip(low)");

        var rMid = EraDuelEventAuditHarness.RunDuelEvent(39955, "equip", target, MakeScopes(maleOwner, opp, null, target),
            Append(("fallenNekrozDesireBand", "mid")));
        rMid.AssertSucceeded("EraDuel_39955_equip(mid)");

        var rHigh = EraDuelEventAuditHarness.RunDuelEvent(39955, "equip", target, MakeScopes(maleOwner, opp, null, target),
            Append(("fallenNekrozDesireBand", "high")));
        rHigh.AssertSucceeded("EraDuel_39955_equip(high)");

        string lowText = string.Join("\n", rLow.Lines);
        string midText = string.Join("\n", rMid.Lines);
        string highText = string.Join("\n", rHigh.Lines);
        Assert.AreNotEqual(lowText, highText, "39955_equip low and high desire bands must take different branches");
        Assert.AreNotEqual(midText, highText, "39955_equip mid and high desire bands must take different branches");

        // 39956:milk — verify both 'master' and 'machine' branches (self_chara_conditions fix)
        var rMaster = EraDuelEventAuditHarness.RunDuelEvent(39956, "milk", target, MakeScopes(maleOwner, opp, null, target),
            Append(("fallenNekrozMilkBranch", "master")));
        rMaster.AssertSucceeded("EraDuel_39956_milk(master)");

        // With female owner (no penis) and machine branch, must NOT run paired P_missionary
        var rMachine = EraDuelEventAuditHarness.RunDuelEvent(39956, "milk", target, MakeScopes(femOwner, opp, null, target),
            Append(("fallenNekrozMilkBranch", "machine")));
        rMachine.AssertSucceeded("EraDuel_39956_milk(machine)");

        // 79798:night — paired owner (Male) -> target (Female)
        EraDuelEventAuditHarness.RunDuelEvent(79798, "night", target, MakeScopes(maleOwner, opp, null, target))
            .AssertSucceeded("EraDuel_79798_night");
    }

    [Test]
    public void FallenNekroz_EligibilityGates_Enforced()
    {
        var femOwner = EraDuelEventAuditHarness.CreateActor("FnekGateFemOwner", isMale: false);
        var opp = EraDuelEventAuditHarness.CreateActor("FnekGateOpp", isMale: false);
        var target = EraDuelEventAuditHarness.CreateActor("FnekGateTarget", isMale: false);
        var tempTarget = EraDuelEventAuditHarness.CreateActor("FnekGateTemp", isMale: false, temporary: true);

        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(39952, "equip", tempTarget, MakeScopes(femOwner, opp, null, tempTarget)).Started);
        // 79798:night requires HasPenis("duelOwner")
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(79798, "night", target, MakeScopes(femOwner, opp, null, target)).Started);
    }

    [Test]
    public void Lua_FallenNekroz_39952_Equip_And_39956_Milk_Fire()
    {
        // 39952 on MZone + 38033121 (DMG) in GY -> Quick Effect places self in SZone, revives & equips DMG -> duel:39952:equip
        string lua39952 = WrapLua(@"
Debug.AddCard(39952,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.AddCard(38033121,0,0,LOCATION_GRAVE,0,POS_FACEUP)
");
        bool did39952 = false;
        var (_, hits39952) = EraDuelEventAuditHarness.RunLuaScenario(lua39952, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!did39952)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 39952);
                    if (act >= 0) { did39952 = true; return p.Activate(act); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits39952, "duel:39952:equip", out _), "Expected duel:39952:equip");

        // 39956 on MZone + 38033121 in GY -> equips (duel:39956:equip), then Battle Phase -> milk (duel:39956:milk)
        string lua39956 = WrapLua(@"
Debug.AddCard(39956,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.AddCard(38033121,0,0,LOCATION_GRAVE,0,POS_FACEUP)
");
        bool didEquip = false;
        bool enteredBattle = false;
        bool didMilk = false;
        var (_, hits39956) = EraDuelEventAuditHarness.RunLuaScenario(lua39956, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!didEquip)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 39956);
                    if (act >= 0) { didEquip = true; return p.Activate(act); }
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
                    int act = EraDuelEventAuditHarness.FindAct(p, 39956);
                    if (act >= 0) { didMilk = true; return p.Activate(act); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits39956, "duel:39956:equip", out _), "Expected duel:39956:equip");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits39956, "duel:39956:milk", out _), "Expected duel:39956:milk");
    }

    // =========================================================================
    // PART 3: EraPredictionPrincess — All 8 Events + Male Opponent + Lua
    // =========================================================================

    [Test]
    public void PredictionPrincess_All8Events_AndBranches_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("PpOwner", isMale: true);
        var femOpp = EraDuelEventAuditHarness.CreateActor("PpFemOpp", isMale: false);
        var maleOpp = EraDuelEventAuditHarness.CreateActor("PpMaleOpp", isMale: true);

        // 59520:ss (tier 1 & tier 4)
        EraDuelEventAuditHarness.RunDuelEvent(59520, "ss", femOpp, MakeScopes(owner, femOpp), Append(("ppTier", "1")))
            .AssertSucceeded("EraDuel_59520_ss(t1)");
        EraDuelEventAuditHarness.RunDuelEvent(59520, "ss", femOpp, MakeScopes(owner, femOpp), Append(("ppTier", "4")))
            .AssertSucceeded("EraDuel_59520_ss(t4)");

        // 59520:turnStart — without Bibliomuse (duelCounters=0)
        EraDuelEventAuditHarness.RunDuelEvent(59520, "turnStart", femOpp, MakeScopes(owner, femOpp),
            Append(("duelCounters", "0"), ("ppTier", "1"), ("ppMast", "m")))
            .AssertSucceeded("EraDuel_59520_turnStart(noBib)");

        // 59520:turnStart — with Bibliomuse (duelCounters=1), all 3 ppMast variants + body shuffle
        foreach (string mast in new[] { "b", "c", "m" })
        {
            EraDuelEventAuditHarness.RunDuelEvent(59520, "turnStart", femOpp, MakeScopes(owner, femOpp),
                Append(("duelCounters", "1"), ("ppTier", "4"), ("ppMast", mast), ("ppBodyShuffle", "1")))
                .AssertSucceeded($"EraDuel_59520_turnStart(bib,mast={mast})");
        }

        // 59520:turnStart — Male opponent with ppMast="b" verifies fallback works without stall/failure
        EraDuelEventAuditHarness.RunDuelEvent(59520, "turnStart", maleOpp, MakeScopes(owner, maleOpp),
            Append(("duelCounters", "1"), ("ppTier", "2"), ("ppMast", "b"), ("ppBodyShuffle", "0")))
            .AssertSucceeded("EraDuel_59520_turnStart(maleOpp,mast=b)");

        // 59520:chain
        EraDuelEventAuditHarness.RunDuelEvent(59520, "chain", femOpp, MakeScopes(owner, femOpp),
            Append(("ppTier", "2"), ("ppMast", "c")))
            .AssertSucceeded("EraDuel_59520_chain");

        // 59521:p_expose, coin_expose, coin_expose_biblio
        EraDuelEventAuditHarness.RunDuelEvent(59521, "p_expose", femOpp, MakeScopes(owner, femOpp),
            Append(("ppTier", "3")))
            .AssertSucceeded("EraDuel_59521_p_expose");
        EraDuelEventAuditHarness.RunDuelEvent(59521, "coin_expose", femOpp, MakeScopes(owner, femOpp),
            Append(("duelCounters", "2")))
            .AssertSucceeded("EraDuel_59521_coin_expose");
        EraDuelEventAuditHarness.RunDuelEvent(59521, "coin_expose_biblio", femOpp, MakeScopes(owner, femOpp),
            Append(("duelCounters", "3"), ("ppTier", "4")))
            .AssertSucceeded("EraDuel_59521_coin_expose_biblio");

        // 59524:peek & 59525:peek
        EraDuelEventAuditHarness.RunDuelEvent(59524, "peek", femOpp, MakeScopes(owner, femOpp),
            Append(("ppTier", "2")))
            .AssertSucceeded("EraDuel_59524_peek");
        EraDuelEventAuditHarness.RunDuelEvent(59525, "peek", femOpp, MakeScopes(owner, femOpp),
            Append(("ppTier", "4")))
            .AssertSucceeded("EraDuel_59525_peek");
    }

    [Test]
    public void PredictionPrincess_EligibilityGates_RejectTempOpponent()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("PpGateOwner", isMale: true);
        var tempOpp = EraDuelEventAuditHarness.CreateActor("PpGateTempOpp", isMale: false, temporary: true);

        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(59520, "ss", tempOpp, MakeScopes(owner, tempOpp)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(59521, "p_expose", tempOpp, MakeScopes(owner, tempOpp)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(59524, "peek", tempOpp, MakeScopes(owner, tempOpp)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(59525, "peek", tempOpp, MakeScopes(owner, tempOpp)).Started);
    }

    [Test]
    public void Lua_PredictionPrincess_59521_PExpose_And_59520_SS_Fire()
    {
        // 59521 face-up in SZone (Pendulum), 59526 (Bibliomuse) face-up on MZone (also SPP) -> activate 59521 P① -> duel:59521:p_expose
        string lua59521 = WrapLua(@"
Debug.AddCard(59521,0,0,LOCATION_SZONE,0,POS_FACEUP)
Debug.AddCard(59526,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
");
        bool did59521 = false;
        var (_, hits59521) = EraDuelEventAuditHarness.RunLuaScenario(lua59521, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!did59521)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 59521);
                    if (act >= 0) { did59521 = true; return p.Activate(act); }
                }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits59521, "duel:59521:p_expose", out _), "Expected duel:59521:p_expose");

        // 59520 Xyz Summoned using 2 Lv9 Fairies (59524 + 59525) while face-up 59526 (Bibliomuse) remains on field -> duel:59520:ss
        string lua59520 = WrapLua(@"
Debug.AddCard(59524,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(59525,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(59526,0,0,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
Debug.AddCard(59520,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
");
        bool didXyz = false;
        var (_, hits59520) = EraDuelEventAuditHarness.RunLuaScenario(lua59520, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!didXyz)
                {
                    int sp = EraDuelEventAuditHarness.FindSpSummon(p, 59520);
                    if (sp >= 0) { didXyz = true; return p.SpSummon(sp); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectCard)
            {
                // Pick 59524 & 59525 as Xyz materials so 59526 (Bibliomuse) stays face-up on field
                var picks = new List<int>();
                for (int i = 0; i < p.Cards.Count; i++)
                    if (p.Cards[i].Card.Code == 59524 || p.Cards[i].Card.Code == 59525)
                        picks.Add(i);
                if (picks.Count >= p.Min) return p.Select(picks.Take(p.Min).ToList());
            }
            if (p.Kind == OcgPromptKind.SelectChain)
                return p.Activatable.Any(a => a.Forced) ? p.Chain(0) : p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits59520, "duel:59520:ss", out _), "Expected duel:59520:ss");
    }

    // =========================================================================
    // PART 4: EraGroomRitualBeast — All 6 Events + Eligibility + Lua
    // =========================================================================

    [Test]
    public void GroomRitualBeast_All6Events_Succeed()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("GrbMaleOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("GrbOpp", isMale: false);
        var beast = EraDuelEventAuditHarness.CreateActor("GrbBeast", isMale: false);

        // Paired reverse-rape events (doer=duelTargets Female, receiver=duelOwner Male)
        EraDuelEventAuditHarness.RunDuelEvent(59670, "ride", beast, MakeScopes(maleOwner, opp, null, beast))
            .AssertSucceeded("EraDuel_59670_ride");
        EraDuelEventAuditHarness.RunDuelEvent(59678, "kiss", beast, MakeScopes(maleOwner, opp, null, beast))
            .AssertSucceeded("EraDuel_59678_kiss");
        EraDuelEventAuditHarness.RunDuelEvent(59678, "oral", beast, MakeScopes(maleOwner, opp, null, beast))
            .AssertSucceeded("EraDuel_59678_oral");
        EraDuelEventAuditHarness.RunDuelEvent(59678, "breast", beast, MakeScopes(maleOwner, opp, null, beast))
            .AssertSucceeded("EraDuel_59678_breast");

        // Narration-only festival events
        EraDuelEventAuditHarness.RunDuelEvent(79736, "feast", maleOwner, MakeScopes(maleOwner, opp, null, beast))
            .AssertSucceeded("EraDuel_79736_feast");
        EraDuelEventAuditHarness.RunDuelEvent(79736, "feast_female", beast, MakeScopes(maleOwner, opp, null, beast))
            .AssertSucceeded("EraDuel_79736_feast_female");
    }

    [Test]
    public void GroomRitualBeast_EligibilityGates_Enforced()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("GrbGateMaleOwner", isMale: true);
        var femOwner = EraDuelEventAuditHarness.CreateActor("GrbGateFemOwner", isMale: false);
        var opp = EraDuelEventAuditHarness.CreateActor("GrbGateOpp", isMale: false);
        var femBeast = EraDuelEventAuditHarness.CreateActor("GrbGateFemBeast", isMale: false);
        var maleTarget = EraDuelEventAuditHarness.CreateActor("GrbGateMaleTarget", isMale: true);

        // Female owner lacks penis -> rejected for ride & 59678 service
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(59670, "ride", femBeast, MakeScopes(femOwner, opp, null, femBeast)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(59678, "oral", femBeast, MakeScopes(femOwner, opp, null, femBeast)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(59678, "breast", femBeast, MakeScopes(femOwner, opp, null, femBeast)).Started);

        // Male target lacks vagina / breast -> rejected for ride & breast
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(59670, "ride", maleTarget, MakeScopes(maleOwner, opp, null, maleTarget)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(59678, "breast", maleTarget, MakeScopes(maleOwner, opp, null, maleTarget)).Started);
    }

    [Test]
    public void Lua_GroomRitualBeast_79732_Ride_And_59678_SetTrigger_Fire()
    {
        // 79732 Quick-Play overlays 59670 (Lara) onto 59674 (Ulti-Lara) -> emits duel:59670:ride
        string luaRide = WrapLua(@"
Debug.AddCard(59670,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(59674,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(79732,0,0,LOCATION_HAND,0,POS_FACEDOWN)
");
        bool did79732 = false;
        var (_, hitsRide) = EraDuelEventAuditHarness.RunLuaScenario(luaRide, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!did79732)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, 79732);
                    if (act >= 0) { did79732 = true; return p.Activate(act); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsRide, "duel:59670:ride", out _), "Expected duel:59670:ride");

        // 59678 face-up on field + set 79732 from hand -> mandatory e2a fires -> emits duel:59678:{kiss|oral|breast}
        string luaSet = WrapLua(@"
Debug.AddCard(59678,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.AddCard(79732,0,0,LOCATION_HAND,0,POS_FACEDOWN)
");
        bool didSet = false;
        var (_, hitsSet) = EraDuelEventAuditHarness.RunLuaScenario(luaSet, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!didSet && p.SSettable.Count > 0)
                {
                    didSet = true;
                    return p.SetSpellTrap(0);
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        bool hit59678 = EraDuelEventAuditHarness.HasHit(hitsSet, "duel:59678:kiss", out _)
            || EraDuelEventAuditHarness.HasHit(hitsSet, "duel:59678:oral", out _)
            || EraDuelEventAuditHarness.HasHit(hitsSet, "duel:59678:breast", out _);
        Assert.IsTrue(hit59678, "Expected duel:59678:kiss, oral, or breast");
    }

    // =========================================================================
    // PART 5: EraCorruptedMercenary — All 5 Events + Eligibility + Lua
    // =========================================================================

    [Test]
    public void CorruptedMercenary_All5Events_Succeed()
    {
        var femOwner = EraDuelEventAuditHarness.CreateActor("CmFemOwner", isMale: false);
        var maleOwner = EraDuelEventAuditHarness.CreateActor("CmMaleOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("CmOpp", isMale: true);
        var merc = EraDuelEventAuditHarness.CreateActor("CmMerc", isMale: true);

        // 39620:endPhase (Male merc -> Female owner, com_sex_P_missionary)
        EraDuelEventAuditHarness.RunDuelEvent(39620, "endPhase", femOwner, MakeScopes(femOwner, opp, merc))
            .AssertSucceeded("EraDuel_39620_endPhase");

        // 39621:endPhase (Male merc -> Female owner & Male owner, com_sex_finger_caress_A)
        EraDuelEventAuditHarness.RunDuelEvent(39621, "endPhase", femOwner, MakeScopes(femOwner, opp, merc))
            .AssertSucceeded("EraDuel_39621_endPhase(fem)");
        EraDuelEventAuditHarness.RunDuelEvent(39621, "endPhase", maleOwner, MakeScopes(maleOwner, opp, merc))
            .AssertSucceeded("EraDuel_39621_endPhase(male)");

        // 39622:endPhase (solo expose on owner)
        EraDuelEventAuditHarness.RunDuelEvent(39622, "endPhase", femOwner, MakeScopes(femOwner, opp, merc))
            .AssertSucceeded("EraDuel_39622_endPhase");

        // 39623:endPhase (solo rope bind on owner)
        EraDuelEventAuditHarness.RunDuelEvent(39623, "endPhase", femOwner, MakeScopes(femOwner, opp, merc))
            .AssertSucceeded("EraDuel_39623_endPhase");

        // 39624:endPhase (Male merc -> Female owner, com_sex_finger_caress_B_force with ignoreRequireExisting)
        EraDuelEventAuditHarness.RunDuelEvent(39624, "endPhase", femOwner, MakeScopes(femOwner, opp, merc))
            .AssertSucceeded("EraDuel_39624_endPhase");
    }

    [Test]
    public void CorruptedMercenary_EligibilityGates_Enforced()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("CmGateMaleOwner", isMale: true);
        var femOwner = EraDuelEventAuditHarness.CreateActor("CmGateFemOwner", isMale: false);
        var tempOwner = EraDuelEventAuditHarness.CreateActor("CmGateTempOwner", isMale: false, temporary: true);
        var opp = EraDuelEventAuditHarness.CreateActor("CmGateOpp", isMale: true);
        var maleMerc = EraDuelEventAuditHarness.CreateActor("CmGateMaleMerc", isMale: true);
        var femMerc = EraDuelEventAuditHarness.CreateActor("CmGateFemMerc", isMale: false);

        // 39620 requires penis on source & vagina on owner
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(39620, "endPhase", maleOwner, MakeScopes(maleOwner, opp, maleMerc)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(39620, "endPhase", femOwner, MakeScopes(femOwner, opp, femMerc)).Started);

        // 39624 requires breast on owner
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(39624, "endPhase", maleOwner, MakeScopes(maleOwner, opp, maleMerc)).Started);

        // 39622 & 39623 require Defined("duelOwner")
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(39622, "endPhase", tempOwner, MakeScopes(tempOwner, opp, maleMerc)).Started);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(39623, "endPhase", tempOwner, MakeScopes(tempOwner, opp, maleMerc)).Started);
    }

    [Test]
    public void Lua_CorruptedMercenary_39621_And_39624_EndPhase_Fire()
    {
        // 39621 (Pety) and 39624 (Izuri) on P0 field -> End Phase -> mandatory triggers emit duel:39621:endPhase & duel:39624:endPhase
        string lua = WrapLua(@"
Debug.AddCard(39621,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39624,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
");
        bool endedP0 = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, idx) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!endedP0) { endedP0 = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
                return p.Activatable.Count > 0 ? p.Chain(0) : p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        }, maxSteps: 200);
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39621:endPhase", out _), "Expected duel:39621:endPhase");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39624:endPhase", out _), "Expected duel:39624:endPhase");
    }
}
