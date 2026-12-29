using System;
using System.Collections.Generic;
using MistEra.Duels.Ocg;
using NUnit.Framework;

/// <summary>
/// Comprehensive EditMode audit tests for EraSlime (22 events), EraTentacle (34 events),
/// and EraSugarRush (10 events) — 66 events total.
/// Verifies both real Event/COM execution (zero AP failures) and Lua Stage.Notify emission + polarity.
/// </summary>
public class EraAudit_SlimeTentacleSugarRushChecks
{
    const string SlimeGender =
        "EraGenderTable={[39755]=1,[39756]=1,[39757]=1,[39758]=1,[39759]=1,[59750]=1,[59751]=1,[59752]=1,[59753]=1,[14558127]=1,[72270339]=1}\n";
    const string TentacleGender =
        "EraGenderTable={[39700]=2,[39701]=2,[39702]=2,[39703]=2,[39704]=1,[39705]=2,[39707]=2,[59700]=1,[59702]=1,[39930]=2,[39931]=2,[59930]=2,[59931]=2,[59932]=2,[14558127]=1,[72270339]=1}\n";
    const string SugarGender =
        "EraGenderTable={[59680]=1,[59681]=2,[59682]=1,[14558127]=1,[72270339]=1}\n";

    [TearDown]
    public void TearDown()
    {
        EraDuelEventAuditHarness.CleanupActors();
    }

    static Dictionary<string, List<Character_Trainable>> Scopes(
        Character_Trainable owner,
        Character_Trainable opponent,
        Character_Trainable source,
        Character_Trainable target)
    {
        var scopes = new Dictionary<string, List<Character_Trainable>>();
        if (owner != null) scopes["duelOwner"] = new List<Character_Trainable> { owner };
        if (opponent != null) scopes["duelOpponent"] = new List<Character_Trainable> { opponent };
        if (source != null) scopes["duelSource"] = new List<Character_Trainable> { source };
        if (target != null) scopes["duelTargets"] = new List<Character_Trainable> { target };
        return scopes;
    }

    static Dictionary<string, List<string>> Extra(params (string k, string v)[] pairs)
    {
        var dict = new Dictionary<string, List<string>>();
        foreach (var (k, v) in pairs) dict[k] = new List<string> { v };
        return dict;
    }

    // =========================================================================
    // 1. EraSlime: all 22 events (real Event + COM execution)
    // =========================================================================

    [Test]
    public void EraSlime_All22Events_ExecuteCleanly()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("SlimeOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("SlimeOpp", isMale: false);
        var victim = EraDuelEventAuditHarness.CreateActor("SlimeVictim", isMale: false);

        var solo = Scopes(owner, opp, null, victim);

        var cases = new (int card, string trig, Dictionary<string, List<string>> extra)[]
        {
            (39750, "slime_birth", Extra(("duelCounters", "100"))),
            (39751, "slime_seedbed", Extra(("duelCounters", "200"))),
            (39752, "slime_seedbed", Extra(("duelCounters", "300"))),
            (39753, "slime_birth", Extra(("duelCounters", "300"))),
            (39753, "slime_seedbed", Extra(("duelCounters", "300"))),
            (39754, "slime_seedbed", Extra(("duelCounters", "300"))),
            (39755, "slime_seedbed", Extra(("duelCounters", "100"))),
            (39756, "slime_seedbed", Extra(("duelCounters", "100"))),
            (39757, "slime_seedbed", Extra(("duelCounters", "100"))),
            (39757, "slime_birth", Extra(("duelCounters", "100"))),
            (39758, "slime_seedbed", Extra(("duelCounters", "100"))),
            (39758, "slime_birth", Extra(("duelCounters", "100"))),
            (39759, "slime_seedbed", Extra(("duelCounters", "100"))),
            (39759, "slime_birth", Extra(("duelCounters", "100"))),
            (59751, "slime_seedbed", Extra(("duelCounters", "500"))),
            (59752, "slime_shield", Extra(("duelCounters", "200"))),
            (59752, "slime_seedbed", Extra(("duelCounters", "500"))),
            (59753, "slime_seedbed", Extra(("duelCounters", "500"))),
            (59753, "slime_birth", Extra(("duelCounters", "500"))),
            (79750, "slime_seedbed", Extra(("duelCounters", "300"))),
            (99750, "slime_seedbed", Extra(("duelCounters", "300"))),
            (99751, "slime_seedbed", Extra(("duelCounters", "300"))),
        };

        Assert.AreEqual(22, cases.Length, "Expected all 22 EraSlime events");
        foreach (var (card, trig, extra) in cases)
        {
            var res = EraDuelEventAuditHarness.RunDuelEvent(card, trig, owner, solo, extra);
            res.AssertSucceeded($"EraSlime {card}:{trig}");
        }

        // Also exercise 39755:slime_seedbed intensity-300 branch
        var r300 = EraDuelEventAuditHarness.RunDuelEvent(39755, "slime_seedbed", owner, solo, Extra(("duelCounters", "300")));
        r300.AssertSucceeded("EraSlime 39755:slime_seedbed (300)");
    }

    // =========================================================================
    // 2. EraTentacle: all 34 events (real Event + COM execution)
    // =========================================================================

    [Test]
    public void EraTentacle_All34Events_ExecuteCleanly()
    {
        // Tentacle Bedroom events require Female or Futanari duelOwner.
        var ownerFemale = EraDuelEventAuditHarness.CreateActor("TentacleOwnerF", isMale: false);
        var oppFemale = EraDuelEventAuditHarness.CreateActor("TentacleOppF", isMale: false);
        var sourceMale = EraDuelEventAuditHarness.CreateActor("TentacleMale", isMale: true);
        var victimFemale = EraDuelEventAuditHarness.CreateActor("TentacleVictimF", isMale: false);

        var soloTarget = Scopes(ownerFemale, oppFemale, null, victimFemale);
        var paired = Scopes(ownerFemale, oppFemale, sourceMale, victimFemale);
        var ownerOnly = Scopes(ownerFemale, oppFemale, null, null);

        var cases = new (int card, string trig, Dictionary<string, List<Character_Trainable>> scopes, Dictionary<string, List<string>> extra)[]
        {
            // Tentacle Palace (21 events)
            (39700, "ambush", soloTarget, Extra(("duelCounters", "200"))),
            (39700, "seedbed", soloTarget, Extra(("duelCounters", "400"))),
            (39702, "seedbed_fog", soloTarget, Extra(("duelCounters", "0"))),
            (39703, "capture_stork", paired, Extra(("duelCounters", "300"))),
            (39705, "hypno_oral", paired, null),
            (39706, "larva_weaken", soloTarget, Extra(("duelCounters", "70"))),
            (39706, "larva_bind", soloTarget, Extra(("duelCounters", "1"))),
            (39706, "larva_feed", soloTarget, Extra(("duelCounters", "50"))),
            (39707, "evil_eye", soloTarget, Extra(("duelCounters", "50"))),
            (59701, "swarm_bind", soloTarget, Extra(("duelCounters", "4"))),
            (59701, "swarm_consume", soloTarget, Extra(("duelCounters", "5"))),
            (59701, "swarm_endPhase", soloTarget, Extra(("duelCounters", "4"))),
            (59704, "torture_seedbed", soloTarget, Extra(("duelCounters", "50"))),
            (59704, "rescue", soloTarget, Extra(("duelCounters", "50"))),
            (79770, "egg_seedbed", soloTarget, null),
            (99700, "palace_open", ownerOnly, Extra(("duelCounters", "1000"))),
            (199700, "vine_loss", ownerOnly, Extra(("duelCounters", "500"))),
            (99703, "fallen_vine", soloTarget, Extra(("duelCounters", "100"))),
            (99703, "brush", soloTarget, Extra(("duelCounters", "100"))),
            (99703, "spray", soloTarget, Extra(("duelCounters", "100"))),
            (99831, "tentacle_wall", soloTarget, Extra(("duelCounters", "500"))),

            // Tentacle Bedroom (13 events)
            (39930, "breed", ownerOnly, Extra(("duelCounters", "500"))),
            (39931, "squeeze", ownerOnly, Extra(("duelCounters", "500"))),
            (59930, "contact", ownerOnly, Extra(("duelCounters", "600"))),
            (59930, "nest", ownerOnly, Extra(("duelCounters", "600"))),
            (59931, "contact", ownerOnly, Extra(("duelCounters", "800"))),
            (59931, "nest", ownerOnly, Extra(("duelCounters", "600"))),
            (59932, "contact", ownerOnly, Extra(("duelCounters", "1000"))),
            (59932, "nest", ownerOnly, Extra(("duelCounters", "800"))),
            (79940, "nest", ownerOnly, Extra(("duelCounters", "500"))),
            (79941, "incubate", ownerOnly, Extra(("duelCounters", "500"))),
            (79941, "hatch", ownerOnly, Extra(("duelCounters", "500"))),
            (99830, "assault", ownerOnly, Extra(("duelCounters", "500"))),
            (99831, "wall_owner", ownerOnly, Extra(("duelCounters", "500"))),
        };

        Assert.AreEqual(34, cases.Length, "Expected all 34 EraTentacle events");
        foreach (var (card, trig, scopes, extra) in cases)
        {
            var res = EraDuelEventAuditHarness.RunDuelEvent(card, trig, ownerFemale, scopes, extra);
            res.AssertSucceeded($"EraTentacle {card}:{trig}");
        }

        // Exercise alternate counter/tier branches on key Tentacle events
        EraDuelEventAuditHarness.RunDuelEvent(39702, "seedbed_fog", ownerFemale, soloTarget, Extra(("duelCounters", "2")))
            .AssertSucceeded("EraTentacle 39702:seedbed_fog (own first)");
        EraDuelEventAuditHarness.RunDuelEvent(39703, "capture_stork", ownerFemale, paired, Extra(("duelCounters", "100")))
            .AssertSucceeded("EraTentacle 39703:capture_stork (ignition 100)");
        EraDuelEventAuditHarness.RunDuelEvent(39706, "larva_weaken", ownerFemale, soloTarget, Extra(("duelCounters", "120")))
            .AssertSucceeded("EraTentacle 39706:larva_weaken (120)");
        EraDuelEventAuditHarness.RunDuelEvent(39706, "larva_bind", ownerFemale, soloTarget, Extra(("duelCounters", "3")))
            .AssertSucceeded("EraTentacle 39706:larva_bind (DEF>200)");
        EraDuelEventAuditHarness.RunDuelEvent(59701, "swarm_endPhase", ownerFemale, soloTarget, Extra(("duelCounters", "0")))
            .AssertSucceeded("EraTentacle 59701:swarm_endPhase (tier 0)");
        EraDuelEventAuditHarness.RunDuelEvent(79940, "nest", ownerFemale, ownerOnly, Extra(("duelCounters", "501")))
            .AssertSucceeded("EraTentacle 79940:nest (recover 501)");

        // Exercise Bedroom tentacleTier 1 (51-100) and tier 2 (>100)
        ownerFemale.tentacleBirths = 60;
        EraDuelEventAuditHarness.RunDuelEvent(59930, "contact", ownerFemale, ownerOnly, Extra(("duelCounters", "600")))
            .AssertSucceeded("EraTentacle 59930:contact (tier 1)");
        ownerFemale.tentacleBirths = 120;
        EraDuelEventAuditHarness.RunDuelEvent(79940, "nest", ownerFemale, ownerOnly, Extra(("duelCounters", "500")))
            .AssertSucceeded("EraTentacle 79940:nest (tier 2)");
    }

    // =========================================================================
    // 3. EraSugarRush: all 10 events (real Event + COM execution)
    // =========================================================================

    [Test]
    public void EraSugarRush_All10Events_ExecuteCleanly()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("SugarOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("SugarOpp", isMale: false);
        var victim = EraDuelEventAuditHarness.CreateActor("SugarVictim", isMale: false);

        var targetScopes = Scopes(owner, opp, null, victim);
        var ownerScopes = Scopes(owner, opp, null, null);

        var cases = new (int card, string trig, Dictionary<string, List<Character_Trainable>> scopes)[]
        {
            (79680, "sugar_drug", targetScopes),
            (79680, "sugar_control", ownerScopes),
            (79681, "sugar_drug", targetScopes),
            (79682, "sugar_drug", targetScopes),
            (79682, "sugar_defense", ownerScopes),
            (99680, "sugar_drug", targetScopes),
            (99680, "sugar_nomaterial", ownerScopes),
            (99681, "sugar_drug", targetScopes),
            (99682, "sugar_drug", targetScopes),
            (99682, "sugar_noattack", ownerScopes),
        };

        Assert.AreEqual(10, cases.Length, "Expected all 10 EraSugarRush events");
        foreach (var (card, trig, scopes) in cases)
        {
            var res = EraDuelEventAuditHarness.RunDuelEvent(card, trig, owner, scopes);
            res.AssertSucceeded($"EraSugarRush {card}:{trig}");
        }
    }

    // =========================================================================
    // 4. EraSlime Lua Trigger Scenarios
    // =========================================================================

    [Test]
    public void EraSlime_Lua_c79750_And_c39750_EmitSeedbedAndBirth()
    {
        string lua = SlimeGender + @"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_SIMPLE_AI)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(79750,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(39750,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(39751,0,0,LOCATION_DECK,0,POS_FACEUP)
Debug.AddCard(39752,0,0,LOCATION_DECK,1,POS_FACEUP)
Debug.AddCard(14558127,1,1,LOCATION_GRAVE,0,POS_FACEUP)
Debug.ReloadFieldEnd()
";
        int spellUses = 0;
        bool usedEgg = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (spellUses < 2)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 79750);
                    if (idx >= 0) { spellUses++; return p.Activate(idx); }
                }
                if (!usedEgg)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 39750);
                    if (idx >= 0) { usedEgg = true; return p.Activate(idx); }
                }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79750:slime_seedbed", out var seedHit),
            "Expected duel:79750:slime_seedbed to fire");
        Assert.AreEqual(300, seedHit.Counters);
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39750:slime_birth", out var birthHit),
            "Expected duel:39750:slime_birth to fire");
        Assert.AreEqual(100, birthHit.Counters);
    }

    [Test]
    public void EraSlime_Lua_c39755_And_c39757_IcejadeSeedbedTriggers()
    {
        string lua = SlimeGender + @"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_SIMPLE_AI)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39755,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39757,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(39750,0,0,LOCATION_DECK,0,POS_FACEUP)
Debug.AddCard(14558127,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        bool summonedActi = false, usedKosmo = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!summonedActi && p.Summonable.Count > 0)
                {
                    summonedActi = true;
                    return p.Summon(0);
                }
                if (!usedKosmo)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 39755);
                    if (idx >= 0) { usedKosmo = true; return p.Activate(idx); }
                }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39757:slime_seedbed", out _),
            "Expected duel:39757:slime_seedbed to fire");
        bool saw100 = false, saw300 = false;
        foreach (var h in hits)
        {
            if (h.Id == "duel:39755:slime_seedbed" && h.Counters == 100) saw100 = true;
            if (h.Id == "duel:39755:slime_seedbed" && h.Counters == 300) saw300 = true;
        }
        Assert.IsTrue(saw100, "Expected duel:39755:slime_seedbed (100 self)");
        Assert.IsTrue(saw300, "Expected duel:39755:slime_seedbed (300 opp)");
    }

    [Test]
    public void EraSlime_Lua_c59752_SlimeQueen_EmitsSeedbed()
    {
        string lua = SlimeGender + @"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_SIMPLE_AI)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(59752,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(14558127,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        bool usedQueen = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!usedQueen)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 59752);
                    if (idx >= 0) { usedQueen = true; return p.Activate(idx); }
                }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59752:slime_seedbed", out var hit),
            "Expected duel:59752:slime_seedbed to fire");
        Assert.AreEqual(500, hit.Counters);
    }

    // =========================================================================
    // 5. EraTentacle Lua Trigger Scenarios
    // =========================================================================

    [Test]
    public void EraTentacle_Lua_c39702_SeedbedFog_EndPhase()
    {
        string lua = TentacleGender + @"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_SIMPLE_AI)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39702,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(14558127,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        bool ended = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!ended) { ended = true; return p.EndPhase(); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39702:seedbed_fog", out var hit),
            "Expected duel:39702:seedbed_fog to fire");
        Assert.AreEqual(0, hit.Counters);
    }

    [Test]
    public void EraTentacle_Lua_c39703_CaptureStork_And_c39707_EvilEye()
    {
        string lua = TentacleGender + @"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_SIMPLE_AI)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39703,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39707,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(39700,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(14558127,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(72270339,1,1,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        bool usedEye = false, usedStork = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!usedEye)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 39707);
                    if (idx >= 0) { usedEye = true; return p.Activate(idx); }
                }
                if (!usedStork)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 39703);
                    if (idx >= 0) { usedStork = true; return p.Activate(idx); }
                }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39707:evil_eye", out _),
            "Expected duel:39707:evil_eye to fire");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39703:capture_stork", out var storkHit),
            "Expected duel:39703:capture_stork to fire");
        Assert.AreEqual(100, storkHit.Counters);
    }

    [Test]
    public void EraTentacle_Lua_c39705_HypnoOral_OnBattle()
    {
        string lua = TentacleGender + @"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39705,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39704,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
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
                if (!attacked && p.Attackers.Count > 0)
                {
                    attacked = true;
                    return p.Attack(0);
                }
                return p.Main2();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39705:hypno_oral", out _),
            "Expected duel:39705:hypno_oral to fire");
    }

    [Test]
    public void EraTentacle_Lua_Bedroom_c79940_c79941_c99830_c39930_c59930()
    {
        string lua = TentacleGender + @"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_SIMPLE_AI)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(79940,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(79941,0,0,LOCATION_HAND,1,POS_FACEUP)
Debug.AddCard(39930,0,0,LOCATION_HAND,2,POS_FACEUP)
Debug.AddCard(99830,0,0,LOCATION_SZONE,0,POS_FACEDOWN)
Debug.AddCard(79941,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(79941,0,0,LOCATION_DECK,1,POS_FACEDOWN)
Debug.AddCard(79941,0,0,LOCATION_DECK,2,POS_FACEDOWN)
Debug.AddCard(59930,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(14558127,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(72270339,1,1,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        bool usedField = false, usedSpawn = false, summonedBreed = false, usedAssault = false, contactFused = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!usedField)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 79940);
                    if (idx >= 0) { usedField = true; return p.Activate(idx); }
                }
                if (!usedSpawn)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 79941);
                    if (idx >= 0) { usedSpawn = true; return p.Activate(idx); }
                }
                if (!summonedBreed && p.Summonable.Count > 0)
                {
                    summonedBreed = true;
                    return p.Summon(0);
                }
                if (!usedAssault)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 99830);
                    if (idx >= 0) { usedAssault = true; return p.Activate(idx); }
                }
                if (!contactFused)
                {
                    int idx = EraDuelEventAuditHarness.FindSpSummon(p, 59930);
                    if (idx >= 0) { contactFused = true; return p.SpSummon(idx); }
                }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79940:nest", out _), "Expected duel:79940:nest");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79941:incubate", out _), "Expected duel:79941:incubate");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39930:breed", out _), "Expected duel:39930:breed");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:99830:assault", out _), "Expected duel:99830:assault");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59930:contact", out _), "Expected duel:59930:contact");
    }

    // =========================================================================
    // 6. EraSugarRush Lua Trigger Scenarios
    // =========================================================================

    [Test]
    public void EraSugarRush_Lua_c79680_DrugAndControl()
    {
        string lua = SugarGender + @"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_SIMPLE_AI)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(79680,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(79684,0,0,LOCATION_DECK,0,POS_FACEDOWN)
local opp = Debug.AddCard(14558127,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.PreAddCounter(opp,0x1e08,1)
Debug.ReloadFieldEnd()
";
        bool activated = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!activated)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 79680);
                    if (idx >= 0) { activated = true; return p.Activate(idx); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.Option)
                return p.Choose(1); // Choose opponent monster target
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79680:sugar_drug", out _),
            "Expected duel:79680:sugar_drug to fire");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79680:sugar_control", out _),
            "Expected duel:79680:sugar_control to fire");
    }

    [Test]
    public void EraSugarRush_Lua_c79681_DrugOpponentDuelist()
    {
        string lua = SugarGender + @"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_SIMPLE_AI)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(79681,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.ReloadFieldEnd()
";
        bool activated = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!activated)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 79681);
                    if (idx >= 0) { activated = true; return p.Activate(idx); }
                }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79681:sugar_drug", out var hit),
            "Expected duel:79681:sugar_drug to fire");
        Assert.AreEqual(0, hit.TargetCount, "Expected duelist-target sugar_drug to emit TargetCount=0");
    }

    [Test]
    public void EraSugarRush_Lua_c79682_c99680_c99682_DrugAndPostCues()
    {
        string lua = SugarGender + @"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_SIMPLE_AI)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(79682,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(99680,0,0,LOCATION_SZONE,0,POS_FACEDOWN)
Debug.AddCard(99682,0,0,LOCATION_SZONE,1,POS_FACEDOWN)
Debug.AddCard(59680,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(59681,0,0,LOCATION_EXTRA,1,POS_FACEDOWN)
Debug.AddCard(59682,0,0,LOCATION_EXTRA,2,POS_FACEDOWN)
Debug.AddCard(14558127,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        bool u79682 = false, u99680 = false, u99682 = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!u79682)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 79682);
                    if (idx >= 0) { u79682 = true; return p.Activate(idx); }
                }
                if (!u99680)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 99680);
                    if (idx >= 0) { u99680 = true; return p.Activate(idx); }
                }
                if (!u99682)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 99682);
                    if (idx >= 0) { u99682 = true; return p.Activate(idx); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.Option)
                return p.Choose(1); // Choose opponent monster target
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79682:sugar_drug", out _), "Expected duel:79682:sugar_drug");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79682:sugar_defense", out _), "Expected duel:79682:sugar_defense");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:99680:sugar_drug", out _), "Expected duel:99680:sugar_drug");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:99680:sugar_nomaterial", out _), "Expected duel:99680:sugar_nomaterial");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:99682:sugar_drug", out _), "Expected duel:99682:sugar_drug");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:99682:sugar_noattack", out _), "Expected duel:99682:sugar_noattack");
    }
}
