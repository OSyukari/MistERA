using System;
using System.Collections.Generic;
using System.Linq;
using MistEra.Duels.Ocg;
using NUnit.Framework;

/// <summary>
/// End-to-end EditMode audit tests for EraGeneric (83 events):
/// 1) Runs every single event in EraGeneric_Events.json (all 83, plus multi-branch duelCounters
///    and gender variants) through EraDuelEventAuditHarness.RunDuelEvent(...) + AssertSucceeded(...).
/// 2) Runs live OcgDuel Lua scenarios via EraDuelEventAuditHarness.RunLuaScenario(...) verifying
///    Stage.Notify("duel:<id>:<trigger>", ...) emission and COM polarity across EraGeneric
///    monsters, spells, equips, bookmarks, traps, and card-0 engine notifications.
/// </summary>
public class EraAudit_GenericChecks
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

    static Dictionary<string, List<string>> Counters(int value, params (string key, string val)[] extra)
    {
        var d = new Dictionary<string, List<string>>
        {
            ["duelCounters"] = new List<string> { value.ToString() }
        };
        foreach (var (k, v) in extra) d[k] = new List<string> { v };
        return d;
    }

    static string WrapLua(string bodyLua, string postReloadLua = null, int duelFlags = 0)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append("EraDuelistCode={[0]=1,[1]=2}\n");
        sb.Append("EraDuelistMaxStamina={[0]=2000,[1]=2000}\n");
        sb.Append("EraDuelistShapeDamage={[0]=1000,[1]=1000}\n");
        sb.Append("EraDuelistTechnique={[0]=2,[1]=2}\n");
        sb.Append("EraDuelistAttack={[0]=1500,[1]=1500}\n");
        sb.Append("EraGenderTable={[1]=2,[2]=1,[46986414]=2,[39222]=3,[1225009]=1,[2347656]=1,");
        int[] females = { 36326160, 73810864, 16759958, 39607 };
        foreach (int id in females) sb.Append('[').Append(id).Append("]=1,");
        sb.Append("}\nEraCharacterTable={");
        foreach (int id in OcgLibrary.AllCharacterCardIds()) sb.Append('[').Append(id).Append("]=true,");
        sb.Append("}\nDebug.ReloadFieldBegin(");
        sb.Append(duelFlags != 0 ? duelFlags.ToString() : "DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI");
        sb.Append(",5)\n");
        sb.Append("Debug.SetPlayerInfo(0,8000,0,0)\n");
        sb.Append("Debug.SetPlayerInfo(1,8000,0,0)\n");
        sb.Append(bodyLua);
        sb.Append("\nDebug.ReloadFieldEnd()\n");
        if (!string.IsNullOrEmpty(postReloadLua)) sb.Append(postReloadLua).Append('\n');
        return sb.ToString();
    }

    // =========================================================================
    // PART 1: ALL 83 EraGeneric EVENTS
    // =========================================================================

    [Test]
    public void Generic_SoloOpponentEvents_7_Succeed()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("MaleOwner", isMale: true);
        var femOpp = EraDuelEventAuditHarness.CreateActor("FemOpp", isMale: false);
        var scopes = MakeScopes(maleOwner, femOpp);

        (int card, string trigger, int counters)[] cases =
        {
            (39222, "summon", 0),
            (39614, "parasite", 0),
            (79606, "countdown", 0),
            (79608, "training_room", 800),
            (99605, "factory", 800),
            (99607, "superz", 4),
            (99610, "onahole", 1),
            (99610, "onahole", 2),
        };

        foreach (var (card, trigger, counters) in cases)
        {
            EraDuelEventAuditHarness.RunDuelEvent(card, trigger, femOpp, scopes, Counters(counters))
                .AssertSucceeded($"EraDuel_{card}_{trigger} (c={counters})");
        }
    }

    [Test]
    public void Generic_SoloOwnerEvents_4_Succeed()
    {
        var femOwner = EraDuelEventAuditHarness.CreateActor("FemOwner", isMale: false);
        var maleOpp = EraDuelEventAuditHarness.CreateActor("MaleOpp", isMale: true);
        var scopes = MakeScopes(femOwner, maleOpp);

        (int card, string trigger, int counters)[] cases =
        {
            (139614, "parasite_draw", 0),
            (79490, "contract", 0),
            (79490, "contract", 1),
            (79613, "edge", 3),
            (79613, "climax", 7),
        };

        foreach (var (card, trigger, counters) in cases)
        {
            EraDuelEventAuditHarness.RunDuelEvent(card, trigger, femOwner, scopes, Counters(counters))
                .AssertSucceeded($"EraDuel_{card}_{trigger} (c={counters})");
        }
    }

    [Test]
    public void Generic_SoloTargetEvents_Part1_11_Succeed()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("MaleOwner", isMale: true);
        var femOpp = EraDuelEventAuditHarness.CreateActor("FemOpp", isMale: false);
        var femTarget = EraDuelEventAuditHarness.CreateActor("FemTarget", isMale: false);
        var scopes = MakeScopes(maleOwner, femOpp, null, femTarget);

        (int card, string trigger, int counters)[] cases =
        {
            (39600, "assault", 0),
            (39600, "capture", 0),
            (39613, "battle_boost", 1000),
            (39613, "destroy_boost", 1800),
            (39669, "hijack", 0),
            (79549, "called", 0),
            (79600, "beads", 0),
            (79600, "beads", 1),
            (79603, "lust_mark", 0),
            (79605, "oviposition", 4),
            (79607, "vore", 0),
            (79612, "display", 0),
        };

        foreach (var (card, trigger, counters) in cases)
        {
            EraDuelEventAuditHarness.RunDuelEvent(card, trigger, femTarget, scopes, Counters(counters))
                .AssertSucceeded($"EraDuel_{card}_{trigger} (c={counters})");
        }
    }

    [Test]
    public void Generic_SoloTargetEvents_Part2_10_Succeed()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("MaleOwner", isMale: true);
        var femOpp = EraDuelEventAuditHarness.CreateActor("FemOpp", isMale: false);
        var femTarget = EraDuelEventAuditHarness.CreateActor("FemTarget", isMale: false);
        var scopes = MakeScopes(maleOwner, femOpp, null, femTarget);

        (int card, string trigger, int counters)[] cases =
        {
            (79614, "fem", 0),
            (79616, "desecrate", 0),
            (79618, "steal_female", 0),
            (79631, "forced_dance", 0),
            (79650, "glass_dress", 0),
            (79650, "glass_dress", 1),
            (79655, "brainwash_alt", 0),
            (199602, "release", 0),
            (99604, "strip_bare", 0),
            (99650, "sensory", 0),
            (99650, "sensory", 20),
            (99650, "sensory", 100),
            (99655, "place_hole", 0),
        };

        foreach (var (card, trigger, counters) in cases)
        {
            EraDuelEventAuditHarness.RunDuelEvent(card, trigger, femTarget, scopes, Counters(counters))
                .AssertSucceeded($"EraDuel_{card}_{trigger} (c={counters})");
        }
    }

    [Test]
    public void Generic_StubWithFallbackEvents_5_Succeed()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("MaleOwner", isMale: true);
        var femOpp = EraDuelEventAuditHarness.CreateActor("FemOpp", isMale: false);
        var femTarget = EraDuelEventAuditHarness.CreateActor("FemTarget", isMale: false);

        // 79491:whip (duelOwner -> duelOpponent, stub com_eraduel_dark_duel_attack -> fallback com_sex_eraduel_torture)
        EraDuelEventAuditHarness.RunDuelEvent(79491, "whip", femOpp, MakeScopes(maleOwner, femOpp), Counters(500))
            .AssertSucceeded("EraDuel_79491_whip");

        // Target-scoped stubs with real solo fallbacks
        var targetScopes = MakeScopes(maleOwner, femOpp, null, femTarget);
        (int card, string trigger)[] targetStubs =
        {
            (79604, "updraft"),
            (79611, "horn_shave"),
            (79630, "no_panties"),
            (99620, "fem_trap"),
        };

        foreach (var (card, trigger) in targetStubs)
        {
            EraDuelEventAuditHarness.RunDuelEvent(card, trigger, femTarget, targetScopes, Counters(0))
                .AssertSucceeded($"EraDuel_{card}_{trigger}");
        }
    }

    [Test]
    public void Generic_PairedOwnerOpponentEvents_2_Succeed()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("MaleOwner", isMale: true);
        var femOwner = EraDuelEventAuditHarness.CreateActor("FemOwner", isMale: false);
        var femOpp = EraDuelEventAuditHarness.CreateActor("FemOpp", isMale: false);

        // 79520:inspect — Male owner (com_sex_oral_P) and Female owner (com_sex_oral_V)
        EraDuelEventAuditHarness.RunDuelEvent(79520, "inspect", femOpp, MakeScopes(maleOwner, femOpp), Counters(5))
            .AssertSucceeded("EraDuel_79520_inspect (male owner -> oral_P)");
        EraDuelEventAuditHarness.RunDuelEvent(79520, "inspect", femOpp, MakeScopes(femOwner, femOpp), Counters(5))
            .AssertSucceeded("EraDuel_79520_inspect (female owner -> oral_V)");

        // 79621:lust_pot — both counters=1 and counters=0
        EraDuelEventAuditHarness.RunDuelEvent(79621, "lust_pot", femOpp, MakeScopes(maleOwner, femOpp), Counters(1))
            .AssertSucceeded("EraDuel_79621_lust_pot (c=1)");
        EraDuelEventAuditHarness.RunDuelEvent(79621, "lust_pot", femOpp, MakeScopes(maleOwner, femOpp), Counters(0))
            .AssertSucceeded("EraDuel_79621_lust_pot (c=0)");
    }

    [Test]
    public void Generic_PairedOwnerTargetEvents_7_Succeed()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("MaleOwner", isMale: true);
        var femOpp = EraDuelEventAuditHarness.CreateActor("FemOpp", isMale: false);
        var femTarget = EraDuelEventAuditHarness.CreateActor("FemTarget", isMale: false);
        var futaTarget = EraDuelEventAuditHarness.CreateActor("FutaTarget", isMale: false, futanari: true);
        var scopes = MakeScopes(maleOwner, femOpp, null, femTarget);

        // 79609:interrogate (both branches: counters=0 standard, counters=1 full submission)
        EraDuelEventAuditHarness.RunDuelEvent(79609, "interrogate", femTarget, scopes, Counters(0))
            .AssertSucceeded("EraDuel_79609_interrogate (c=0)");
        EraDuelEventAuditHarness.RunDuelEvent(79609, "interrogate", femTarget, scopes, Counters(1))
            .AssertSucceeded("EraDuel_79609_interrogate (c=1)");

        // 79610:change_heart
        EraDuelEventAuditHarness.RunDuelEvent(79610, "change_heart", femTarget, scopes, Counters(0))
            .AssertSucceeded("EraDuel_79610_change_heart");

        // 179671 / 279671 / 379671 bookmarks (multi-stage AP chains)
        EraDuelEventAuditHarness.RunDuelEvent(179671, "bookmark_wife", femTarget, scopes, Counters(1800))
            .AssertSucceeded("EraDuel_179671_bookmark_wife");
        EraDuelEventAuditHarness.RunDuelEvent(279671, "bookmark_bitch", femTarget, scopes, Counters(1000))
            .AssertSucceeded("EraDuel_279671_bookmark_bitch");
        EraDuelEventAuditHarness.RunDuelEvent(379671, "bookmark_chain", femTarget, scopes, Counters(0))
            .AssertSucceeded("EraDuel_379671_bookmark_chain");

        // 79672:penetrate
        EraDuelEventAuditHarness.RunDuelEvent(79672, "penetrate", femTarget, scopes, Counters(1500))
            .AssertSucceeded("EraDuel_79672_penetrate");

        // 79673:futa_stone (requires HasPenis(duelTargets))
        EraDuelEventAuditHarness.RunDuelEvent(79673, "futa_stone", futaTarget, MakeScopes(maleOwner, femOpp, null, futaTarget), Counters(0))
            .AssertSucceeded("EraDuel_79673_futa_stone");
    }

    [Test]
    public void Generic_PairedSourceTargetEvents_5_Succeed()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("MaleOwner", isMale: true);
        var femOpp = EraDuelEventAuditHarness.CreateActor("FemOpp", isMale: false);
        var maleSrc = EraDuelEventAuditHarness.CreateActor("MaleSrc", isMale: true);
        var futaSrc = EraDuelEventAuditHarness.CreateActor("FutaSrc", isMale: false, futanari: true);
        var femSrc = EraDuelEventAuditHarness.CreateActor("FemSrc", isMale: false);
        var femTarget = EraDuelEventAuditHarness.CreateActor("FemTarget", isMale: false);

        // 79601:blessing_futa (futa source -> fem target)
        EraDuelEventAuditHarness.RunDuelEvent(79601, "blessing_futa", femTarget, MakeScopes(maleOwner, femOpp, futaSrc, femTarget), Counters(0))
            .AssertSucceeded("EraDuel_79601_blessing_futa");

        // 79602:kiss (fem source -> fem target, ignoreRequireExisting:true on com_sex_oral_kiss_tongue)
        EraDuelEventAuditHarness.RunDuelEvent(79602, "kiss", femTarget, MakeScopes(maleOwner, femOpp, femSrc, femTarget), Counters(0))
            .AssertSucceeded("EraDuel_79602_kiss");

        // 79620:honeypot (male source -> fem target)
        EraDuelEventAuditHarness.RunDuelEvent(79620, "honeypot", femTarget, MakeScopes(maleOwner, femOpp, maleSrc, femTarget), Counters(0))
            .AssertSucceeded("EraDuel_79620_honeypot");

        // 99608:cramped (counters=1 M/F missionary; counters=2 F/F paired caress)
        EraDuelEventAuditHarness.RunDuelEvent(99608, "cramped", femTarget, MakeScopes(maleOwner, femOpp, maleSrc, femTarget), Counters(1))
            .AssertSucceeded("EraDuel_99608_cramped (c=1 M/F)");
        EraDuelEventAuditHarness.RunDuelEvent(99608, "cramped", femTarget, MakeScopes(maleOwner, femOpp, femSrc, femTarget), Counters(2))
            .AssertSucceeded("EraDuel_99608_cramped (c=2 F/F)");

        // 99655:drain (male/futa source -> fem Labrynth Onahole target)
        EraDuelEventAuditHarness.RunDuelEvent(99655, "drain", femTarget, MakeScopes(maleOwner, femOpp, maleSrc, femTarget), Counters(0))
            .AssertSucceeded("EraDuel_99655_drain");
    }

    [Test]
    public void Generic_NarrationOnlyEvents_Part1_14_Succeed()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("MaleOwner", isMale: true);
        var femOpp = EraDuelEventAuditHarness.CreateActor("FemOpp", isMale: false);
        var femTarget = EraDuelEventAuditHarness.CreateActor("FemTarget", isMale: false);
        var maleTarget = EraDuelEventAuditHarness.CreateActor("MaleTarget", isMale: true);

        (int card, string trigger, bool targetIsMale)[] cases =
        {
            (39610, "hypnotize", false),
            (39611, "charm", false),
            (39612, "summon_duelist", false),
            (39612, "transform", false),
            (39613, "reveal", false),
            (39660, "seduce", false),
            (39670, "revive_male", true),
            (59539, "ransom", false),
            (59539, "end_phase", false),
            (59880, "place_room", false),
            (59890, "steal", false),
            (59891, "revive", false),
            (59892, "capture", false),
            (59920, "brainwash", false),
        };

        foreach (var (card, trigger, targetIsMale) in cases)
        {
            var t = targetIsMale ? maleTarget : femTarget;
            var scopes = MakeScopes(maleOwner, femOpp, null, t);
            EraDuelEventAuditHarness.RunDuelEvent(card, trigger, t, scopes, Counters(1))
                .AssertSucceeded($"EraDuel_{card}_{trigger}");
        }
    }

    [Test]
    public void Generic_NarrationOnlyEvents_Part2_15_Succeed()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("MaleOwner", isMale: true);
        var femOpp = EraDuelEventAuditHarness.CreateActor("FemOpp", isMale: false);
        var femTarget = EraDuelEventAuditHarness.CreateActor("FemTarget", isMale: false);
        var scopes = MakeScopes(maleOwner, femOpp, null, femTarget);

        (int card, string trigger, int counters)[] cases =
        {
            (79615, "swap", 0),
            (79622, "market", 4),
            (79623, "hostage", 0),
            (79624, "slot", 0),
            (79637, "honey_trap", 0),
            (79667, "sell", 1),
            (79668, "prep", 1),
            (79669, "rule_event", 1500),
            (79671, "generate", 179671),
            (99586, "violate", 0),
            (99600, "strip", 0),
            (99601, "hypno_force", 0),
            (99602, "timestop", 0),
            (99606, "karma", 0),
        };

        foreach (var (card, trigger, counters) in cases)
        {
            EraDuelEventAuditHarness.RunDuelEvent(card, trigger, femTarget, scopes, Counters(counters))
                .AssertSucceeded($"EraDuel_{card}_{trigger}");
        }

        // 99603:surgery — all 6 modes (1..6)
        for (int mode = 1; mode <= 6; mode++)
        {
            EraDuelEventAuditHarness.RunDuelEvent(99603, "surgery", maleOwner, scopes, Counters(mode))
                .AssertSucceeded($"EraDuel_99603_surgery (mode={mode})");
        }
    }

    [Test]
    public void Generic_EngineCard0Events_3_Succeed()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("MaleOwner", isMale: true);
        var femOpp = EraDuelEventAuditHarness.CreateActor("FemOpp", isMale: false);
        var femTarget = EraDuelEventAuditHarness.CreateActor("FemTarget", isMale: false);
        var scopes = MakeScopes(maleOwner, femOpp, null, femTarget);

        EraDuelEventAuditHarness.RunDuelEvent(0, "obtain_card", femTarget, scopes, Counters(0))
            .AssertSucceeded("EraDuel_0_obtain_card");
        EraDuelEventAuditHarness.RunDuelEvent(0, "arousal_set", femTarget, scopes, Counters(0))
            .AssertSucceeded("EraDuel_0_arousal_set");
        EraDuelEventAuditHarness.RunDuelEvent(0, "aphrodisiac_counter", femTarget, scopes, Counters(2))
            .AssertSucceeded("EraDuel_0_aphrodisiac_counter");
    }

    // =========================================================================
    // PART 2: LIVE LUA TRIGGER SCENARIOS (OcgDuel -> Stage.Notify)
    // =========================================================================

    [Test]
    public void Lua_Generic_39600_AssaultAndCapture_FiresTriggers()
    {
        string lua = WrapLua(@"
Debug.AddCard(39600,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(36326160,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
");
        bool enteredBp = false, attacked = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!enteredBp && p.CanBattlePhase) { enteredBp = true; return p.BattlePhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!attacked && p.Attackers.Count > 0) { attacked = true; return p.Attack(0); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39600:assault", out _), "Expected duel:39600:assault");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39600:capture", out _), "Expected duel:39600:capture");
    }

    [Test]
    public void Lua_Generic_39614_ParasiteSummon_FiresTrigger()
    {
        // 39614 is Level 7 -> provide 2 tributes on P0 MZONE so it can be Normal (Tribute) Summoned
        string lua = WrapLua(@"
Debug.AddCard(39614,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(46986414,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(46986414,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(46986414,1,1,LOCATION_DECK,0,POS_FACEDOWN)
");
        bool summoned = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!summoned && p.Summonable.Count > 0) { summoned = true; return p.Summon(0); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39614:parasite", out _), "Expected duel:39614:parasite");
    }

    [Test]
    public void Lua_Generic_79490_Contract_And_79491_Whip_FireTriggers()
    {
        string lua = WrapLua(@"
Debug.AddCard(79490,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(79491,0,0,LOCATION_HAND,0,POS_FACEUP)
");
        bool actContract = false, actWhip = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int i90 = EraDuelEventAuditHarness.FindAct(p, 79490);
                if (!actContract && i90 >= 0) { actContract = true; return p.Activate(i90); }
                int i91 = EraDuelEventAuditHarness.FindAct(p, 79491);
                if (!actWhip && i91 >= 0) { actWhip = true; return p.Activate(i91); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79490:contract", out var h90), "Expected duel:79490:contract");
        Assert.AreEqual(0, h90.Counters);
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79491:whip", out var h91), "Expected duel:79491:whip");
        Assert.AreEqual(500, h91.Counters);
    }

    [Test]
    public void Lua_Generic_79601_BlessingFuta_And_79602_Kiss_FireTriggers()
    {
        // Equip 79601 to catalog Futanari 39222 (satisfies Era.IsFemale + catalog penis polarity check)
        // and equip 79602 to Female 73810864; both attack opponent's Female 36326160.
        string lua79601 = WrapLua(@"
Debug.AddCard(39222,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(79601,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(36326160,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
");
        bool eq1 = false, bp1 = false, atk1 = false;
        var (_, hits1) = EraDuelEventAuditHarness.RunLuaScenario(lua79601, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int i = EraDuelEventAuditHarness.FindAct(p, 79601);
                if (!eq1 && i >= 0) { eq1 = true; return p.Activate(i); }
                if (!bp1 && p.CanBattlePhase) { bp1 = true; return p.BattlePhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!atk1 && p.Attackers.Count > 0) { atk1 = true; return p.Attack(0); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits1, "duel:79601:blessing_futa", out var h1), "Expected duel:79601:blessing_futa");
        Assert.AreEqual(39222, h1.Doer);
        Assert.AreEqual(36326160, h1.FirstTarget);

        string lua79602 = WrapLua(@"
Debug.AddCard(73810864,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(79602,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(36326160,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
");
        bool eq2 = false, bp2 = false, atk2 = false;
        var (_, hits2) = EraDuelEventAuditHarness.RunLuaScenario(lua79602, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int i = EraDuelEventAuditHarness.FindAct(p, 79602);
                if (!eq2 && i >= 0) { eq2 = true; return p.Activate(i); }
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
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits2, "duel:79602:kiss", out var h2), "Expected duel:79602:kiss");
        Assert.AreEqual(73810864, h2.Doer);
        Assert.AreEqual(36326160, h2.FirstTarget);
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits2, "duel:0:arousal_set", out _), "Expected duel:0:arousal_set from 79602");
    }

    [Test]
    public void Lua_Generic_79604_Updraft_And_79630_NoPanties_FireTriggers()
    {
        string lua = WrapLua(@"
Debug.AddCard(79604,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(79630,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(36326160,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(15259703,1,1,LOCATION_SZONE,0,POS_FACEUP)
");
        bool act04 = false, act30 = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int i04 = EraDuelEventAuditHarness.FindAct(p, 79604);
                if (!act04 && i04 >= 0) { act04 = true; return p.Activate(i04); }
                int i30 = EraDuelEventAuditHarness.FindAct(p, 79630);
                if (!act30 && i30 >= 0) { act30 = true; return p.Activate(i30); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79604:updraft", out _), "Expected duel:79604:updraft");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79630:no_panties", out _), "Expected duel:79630:no_panties");
    }

    [Test]
    public void Lua_Generic_79609_Interrogate_And_79610_ChangeHeart_FireTriggers()
    {
        string lua = WrapLua(@"
Debug.AddCard(79609,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(79610,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(36326160,1,1,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(73810864,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
");
        bool act09 = false, act10 = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int i09 = EraDuelEventAuditHarness.FindAct(p, 79609);
                if (!act09 && i09 >= 0) { act09 = true; return p.Activate(i09); }
                int i10 = EraDuelEventAuditHarness.FindAct(p, 79610);
                if (!act10 && i10 >= 0) { act10 = true; return p.Activate(i10); }
                return null;
            }
            if (p.Kind == OcgPromptKind.YesNo) return p.No(); // keep 79610 in hand so we can activate it next
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79609:interrogate", out _), "Expected duel:79609:interrogate");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79610:change_heart", out _), "Expected duel:79610:change_heart");
    }

    [Test]
    public void Lua_Generic_79613_EdgingRace_FiresEdgeTrigger()
    {
        // Field Zone is LOCATION_SZONE, seq 5
        string lua = WrapLua(@"
Debug.AddCard(79613,0,0,LOCATION_SZONE,5,POS_FACEUP)
Debug.AddCard(46986414,0,0,LOCATION_DECK,0,POS_FACEDOWN)
");
        bool activated = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int i = EraDuelEventAuditHarness.FindAct(p, 79613);
                if (!activated && i >= 0) { activated = true; return p.Activate(i); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79613:edge", out var h), "Expected duel:79613:edge");
        Assert.AreEqual(1, h.Counters);
    }

    [Test]
    public void Lua_Generic_79620_Honeypot_And_79621_LustPot_FireTriggers()
    {
        string lua = WrapLua(@"
Debug.AddCard(36326160,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(46986414,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(79620,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(79621,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(46986414,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(46986414,0,0,LOCATION_DECK,0,POS_FACEDOWN)
");
        bool act20 = false, act21 = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int i20 = EraDuelEventAuditHarness.FindAct(p, 79620);
                if (!act20 && i20 >= 0) { act20 = true; return p.Activate(i20); }
                int i21 = EraDuelEventAuditHarness.FindAct(p, 79621);
                if (!act21 && i21 >= 0) { act21 = true; return p.Activate(i21); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        }, eraSource: (k, tp, v) => k == "pot_of_lust_sex_accepted" ? 1 : (k == "pot_of_lust_climax" ? 1 : 0));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79620:honeypot", out var h20), "Expected duel:79620:honeypot");
        Assert.AreEqual(46986414, h20.Doer);
        Assert.AreEqual(36326160, h20.FirstTarget);
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79621:lust_pot", out var h21), "Expected duel:79621:lust_pot");
        Assert.AreEqual(1, h21.Counters);
    }

    [Test]
    public void Lua_Generic_79673_FutaStone_FiresTrigger()
    {
        string lua = WrapLua(@"
Debug.AddCard(79673,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(46986414,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(39222,0,0,LOCATION_DECK,0,POS_FACEDOWN)
");
        bool act = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int i = EraDuelEventAuditHarness.FindAct(p, 79673);
                if (!act && i >= 0) { act = true; return p.Activate(i); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79673:futa_stone", out var h), "Expected duel:79673:futa_stone");
        Assert.AreEqual(39222, h.FirstTarget);
    }

    [Test]
    public void Lua_Generic_179671_BookmarkWife_And_379671_BookmarkChain_FireTriggers()
    {
        string lua = WrapLua(@"
Debug.AddCard(15259703,0,0,LOCATION_SZONE,0,POS_FACEUP)
Debug.AddCard(179671,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(379671,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(36326160,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(73810864,1,1,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(16759958,1,1,LOCATION_GRAVE,0,POS_FACEUP)
");
        bool eq1 = false, eq3 = false, ign3 = false, ended = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int i1 = EraDuelEventAuditHarness.FindAct(p, 179671);
                if (!eq1 && i1 >= 0) { eq1 = true; return p.Activate(i1); }
                int i3 = EraDuelEventAuditHarness.FindAct(p, 379671);
                if (!eq3 && i3 >= 0) { eq3 = true; return p.Activate(i3); }
                if (!ign3 && i3 >= 0) { ign3 = true; return p.Activate(i3); }
                if (!ended) { ended = true; return p.EndPhase(); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:379671:bookmark_chain", out _), "Expected duel:379671:bookmark_chain");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:179671:bookmark_wife", out _), "Expected duel:179671:bookmark_wife");
    }

    [Test]
    public void Lua_Generic_99603_Surgery_And_99607_SuperZ_FireTriggers()
    {
        string lua = WrapLua(@"
Debug.AddCard(99603,0,0,LOCATION_SZONE,0,POS_FACEDOWN)
Debug.AddCard(99607,0,0,LOCATION_SZONE,1,POS_FACEDOWN)
Debug.AddCard(46986414,1,1,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(36326160,1,1,LOCATION_GRAVE,1,POS_FACEUP)
Debug.AddCard(46986414,1,1,LOCATION_DECK,0,POS_FACEDOWN)
");
        // Set traps on turn 0, end phase -> on opp turn or our next turn activate? Better: pass DUEL_SIMPLE_AI and activate in turn 2 (p1 turn) or use Trap already set on previous turn.
        // In ygopro-core, Traps added via Debug.AddCard(POS_FACEDOWN) in ReloadField can be activated immediately on turn 1!
        bool act03 = false, act07 = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int i03 = EraDuelEventAuditHarness.FindAct(p, 99603);
                if (!act03 && i03 >= 0) { act03 = true; return p.Activate(i03); }
                int i07 = EraDuelEventAuditHarness.FindAct(p, 99607);
                if (!act07 && i07 >= 0) { act07 = true; return p.Activate(i07); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:99603:surgery", out var h03), "Expected duel:99603:surgery");
        Assert.AreEqual(1, h03.Counters);
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:99607:superz", out _), "Expected duel:99607:superz");
    }

    [Test]
    public void Lua_Generic_99608_Cramped_MF_And_FF_FireTriggers()
    {
        // M/F pair: Dark Magician (46986414, Male) + Ki-sikil (36326160, Female) -> counters=1, polarity checked
        string luaMF = WrapLua(@"
Debug.AddCard(99608,0,0,LOCATION_SZONE,0,POS_FACEDOWN)
Debug.AddCard(46986414,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(36326160,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
");
        bool act1 = false;
        var (_, hitsMF) = EraDuelEventAuditHarness.RunLuaScenario(luaMF, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int i = EraDuelEventAuditHarness.FindAct(p, 99608);
                if (!act1 && i >= 0) { act1 = true; return p.Activate(i); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsMF, "duel:99608:cramped", out var hMF), "Expected duel:99608:cramped (M/F)");
        Assert.AreEqual(1, hMF.Counters);
        Assert.AreEqual(46986414, hMF.Doer);
        Assert.AreEqual(36326160, hMF.FirstTarget);

        // F/F pair: Ki-sikil (36326160) + Lil-la (73810864) -> counters=2 (uses paired_caress branch)
        string luaFF = WrapLua(@"
Debug.AddCard(99608,0,0,LOCATION_SZONE,0,POS_FACEDOWN)
Debug.AddCard(36326160,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(73810864,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
");
        bool act2 = false;
        var (_, hitsFF) = EraDuelEventAuditHarness.RunLuaScenario(luaFF, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int i = EraDuelEventAuditHarness.FindAct(p, 99608);
                if (!act2 && i >= 0) { act2 = true; return p.Activate(i); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        }, checkPolarity: false);
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsFF, "duel:99608:cramped", out var hFF), "Expected duel:99608:cramped (F/F)");
        Assert.AreEqual(2, hFF.Counters);
    }

    [Test]
    public void Lua_Generic_99655_PlaceHole_And_199655_Drain_FireTriggers()
    {
        // Control Arianna (1225009, Female Fiend) + Labrynth Archfiend (48745395, Fiend) so a Fiend
        // always remains on MZONE to unlock 199655 activation the turn it is Set.
        string lua = WrapLua(@"
Debug.AddCard(99655,0,0,LOCATION_SZONE,0,POS_FACEDOWN)
Debug.AddCard(1225009,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(48745395,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(2347656,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(46986414,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
");
        bool act99655 = false, act199655 = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int i99 = EraDuelEventAuditHarness.FindAct(p, 99655);
                if (!act99655 && i99 >= 0) { act99655 = true; return p.Activate(i99); }
                int i199 = EraDuelEventAuditHarness.FindAct(p, 199655);
                if (!act199655 && i199 >= 0) { act199655 = true; return p.Activate(i199); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:99655:place_hole", out _), "Expected duel:99655:place_hole");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:99655:drain", out var hDrain), "Expected duel:99655:drain");
        Assert.AreEqual(46986414, hDrain.Doer);
    }
}
