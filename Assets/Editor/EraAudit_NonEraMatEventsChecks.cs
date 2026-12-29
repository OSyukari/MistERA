using System;
using System.Collections.Generic;
using System.Text;
using MistEra.Duels.Ocg;
using NUnit.Framework;

/// <summary>
/// End-to-end EditMode audit tests for EraNonEra (36 events) and EraMatEvents (27 events):
/// 1) Exercises all 36 EraNonEra events and all 27 EraMatEvents events via EraDuelEventAuditHarness.RunDuelEvent + AssertSucceeded,
///    verifying eligibility, target scopes, appendStrings, and real COM AP execution with zero AP failures.
/// 2) Runs OcgDuel Lua scenarios via EraDuelEventAuditHarness.RunLuaScenario verifying EraNonEra card Lua scripts
///    and era.lua material event hooks emit Stage.Notify("duel:<id>:<trigger>", ...) with valid AP polarity.
/// </summary>
public class EraAudit_NonEraMatEventsChecks
{
    const string NonEraGenderHeader =
        "EraGenderTable={[41230939]=0,[77625948]=0,[3019642]=0,[40418351]=0,[18967507]=0,[93157004]=0,[39987164]=0," +
        "[30741334]=2,[88754763]=2,[97127906]=2,[51192573]=2,[56043446]=0,[17597059]=0,[43730887]=0,[70124586]=0," +
        "[22011689]=0,[44265115]=0,[38761908]=0,[71315423]=2,[120021]=1,[120022]=0,[120023]=0," +
        "[45078193]=1,[38033121]=1,[46986414]=2}\nEraCardTable={}\n";

    [TearDown]
    public void TearDown()
    {
        EraDuelEventAuditHarness.CleanupActors();
    }

    static Dictionary<string, List<Character_Trainable>> Scopes(
        Character_Trainable owner = null,
        Character_Trainable target = null,
        Character_Trainable source = null,
        Character_Trainable opponent = null,
        List<Character_Trainable> all = null)
    {
        var map = new Dictionary<string, List<Character_Trainable>>();
        if (owner != null) map["duelOwner"] = new List<Character_Trainable> { owner };
        if (target != null) map["duelTargets"] = new List<Character_Trainable> { target };
        if (source != null) map["duelSource"] = new List<Character_Trainable> { source };
        if (opponent != null) map["duelOpponent"] = new List<Character_Trainable> { opponent };
        if (all != null)
        {
            map["duelAll"] = all;
        }
        else
        {
            var autoAll = new List<Character_Trainable>();
            if (source != null) autoAll.Add(source);
            if (target != null && !autoAll.Contains(target)) autoAll.Add(target);
            if (owner != null && !autoAll.Contains(owner)) autoAll.Add(owner);
            if (opponent != null && !autoAll.Contains(opponent)) autoAll.Add(opponent);
            if (autoAll.Count > 0) map["duelAll"] = autoAll;
        }
        return map;
    }

    static Dictionary<string, List<string>> Extra(params (string key, string val)[] pairs)
    {
        var d = new Dictionary<string, List<string>>();
        foreach (var (key, val) in pairs)
            d[key] = new List<string> { val };
        return d;
    }

    // =========================================================================
    // 1. EraNonEra Events (all 36 events)
    // =========================================================================

    [TestCase(24070, "equip")]
    [TestCase(24071, "equip")]
    [TestCase(24072, "equip")]
    [TestCase(52004, "equip")]
    [TestCase(52005, "equip")]
    [TestCase(52113, "equip")]
    [TestCase(52114, "equip")]
    public void NonEra_EquipReactions_All7(int cardId, string trigger)
    {
        var target = EraDuelEventAuditHarness.CreateActor("EquippedFemale_" + cardId, isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(
            cardId, trigger, target,
            Scopes(target: target, source: target));
        res.AssertSucceeded($"EraNonEra {cardId}:{trigger}");
    }

    [TestCase(51652, "squat_monster")]
    [TestCase(51651, "squat_monster")]
    public void NonEra_CoachSquat_Monster(int cardId, string trigger)
    {
        var monster = EraDuelEventAuditHarness.CreateActor("Trainee_" + cardId, isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(
            cardId, trigger, monster,
            Scopes(target: monster, source: monster));
        res.AssertSucceeded($"EraNonEra {cardId}:{trigger}");
    }

    [TestCase(51652, "squat_owner")]
    [TestCase(51651, "squat_owner")]
    public void NonEra_CoachSquat_Owner(int cardId, string trigger)
    {
        var owner = EraDuelEventAuditHarness.CreateActor("CoachOwner_" + cardId, isMale: true);
        var res = EraDuelEventAuditHarness.RunDuelEvent(
            cardId, trigger, owner,
            Scopes(owner: owner));
        res.AssertSucceeded($"EraNonEra {cardId}:{trigger}");
    }

    [TestCase(51652, "squat_opponent")]
    [TestCase(51651, "squat_opponent")]
    public void NonEra_CoachSquat_Opponent(int cardId, string trigger)
    {
        var opponent = EraDuelEventAuditHarness.CreateActor("CoachOpponent_" + cardId, isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(
            cardId, trigger, opponent,
            Scopes(opponent: opponent));
        res.AssertSucceeded($"EraNonEra {cardId}:{trigger}");
    }

    [TestCase(27100, "capture")]
    [TestCase(27100, "overflow")]
    [TestCase(27100, "ep_assault")]
    [TestCase(27100, "ep_ray")]
    [TestCase(27100, "ep_birth")]
    [TestCase(27100, "ep_drink")]
    [TestCase(27106, "tribute")]
    [TestCase(27106, "counter")]
    public void NonEra_AlienEvents_All8(int cardId, string trigger)
    {
        var target = EraDuelEventAuditHarness.CreateActor("AlienCaptive_" + cardId + "_" + trigger, isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(
            cardId, trigger, target,
            Scopes(target: target, source: target));
        res.AssertSucceeded($"EraNonEra {cardId}:{trigger}");
    }

    [TestCase(28060, "torture_monster")]
    [TestCase(28061, "torture_monster")]
    public void NonEra_ViserByser_TortureMonster(int cardId, string trigger)
    {
        var target = EraDuelEventAuditHarness.CreateActor("TortureTarget_" + cardId, isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(
            cardId, trigger, target,
            Scopes(target: target, source: target));
        res.AssertSucceeded($"EraNonEra {cardId}:{trigger}");
    }

    [TestCase(28060, "torture_opponent")]
    [TestCase(28061, "torture_opponent")]
    [TestCase(28062, "bind")]
    [TestCase(28062, "endPhase")]
    [TestCase(28063, "bind")]
    [TestCase(28063, "endPhase")]
    public void NonEra_TortureAndHolding_OpponentEvents_All6(int cardId, string trigger)
    {
        var opponent = EraDuelEventAuditHarness.CreateActor("Opponent_" + cardId + "_" + trigger, isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(
            cardId, trigger, opponent,
            Scopes(opponent: opponent));
        res.AssertSucceeded($"EraNonEra {cardId}:{trigger}");
    }

    [TestCase(32407, "swallow")]
    [TestCase(32407, "digest")]
    [TestCase(33005, "control")]
    [TestCase(35252, "banish")]
    [TestCase(36102, "burn")]
    [TestCase(120021, "endPhase_expose")]
    [TestCase(120023, "robe_rip")]
    public void NonEra_MiscAndDMGMaxEvents_All7(int cardId, string trigger)
    {
        var target = EraDuelEventAuditHarness.CreateActor("MiscTarget_" + cardId + "_" + trigger, isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(
            cardId, trigger, target,
            Scopes(target: target, source: target));
        res.AssertSucceeded($"EraNonEra {cardId}:{trigger}");
    }

    // =========================================================================
    // 2. EraMatEvents (all 27 events: 13 SFW + 6 NSFW specific + 8 NSFW generic)
    // =========================================================================

    [TestCase("mat_exo_elis")]
    [TestCase("mat_exo_stella")]
    [TestCase("mat_exo_sophia")]
    [TestCase("mat_exo_irene")]
    [TestCase("mat_exo_martha")]
    [TestCase("mat_cry_elis")]
    [TestCase("mat_cry_stella")]
    [TestCase("mat_cry_sophia")]
    [TestCase("mat_cry_irene")]
    [TestCase("mat_albaz_ecclesia")]
    [TestCase("mat_aluber_ecclesia")]
    [TestCase("mat_fiendsmith_crysister")]
    [TestCase("mat_vaalmonica_lascivia")]
    public void MatEvents_All13SfwNarrationEvents(string trigger)
    {
        var actor = EraDuelEventAuditHarness.CreateActor("MatSfw_" + trigger, isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(
            0, trigger, actor,
            Scopes(source: actor, target: actor),
            allowSafeMode: true);
        res.AssertSucceeded($"EraMatEvents SFW 0:{trigger}");
        Assert.IsNotEmpty(res.Lines, $"SFW material event {trigger} should emit narration lines");
    }

    [TestCase("0")]
    [TestCase("1")]
    [TestCase("2")]
    public void MatEvents_AluberEcclesiaSlave_All3Arms(string arm)
    {
        var aluber = EraDuelEventAuditHarness.CreateActor("Aluber", isMale: true);
        var ecclesia = EraDuelEventAuditHarness.CreateActor("SlaveEcclesia", isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(
            0, "mat_aluber_ecclesia_slave", aluber,
            Scopes(source: aluber, target: ecclesia),
            extraAppend: Extra(("duelRandom3", arm)));
        res.AssertSucceeded($"EraMatEvents 0:mat_aluber_ecclesia_slave arm={arm}");
    }

    [TestCase("mat_catharsister_elistella")]
    [TestCase("mat_catharsister_sophirene")]
    public void MatEvents_CatharsisterPairs_All2(string trigger)
    {
        var sisterA = EraDuelEventAuditHarness.CreateActor("SisterA_" + trigger, isMale: false);
        var sisterB = EraDuelEventAuditHarness.CreateActor("SisterB_" + trigger, isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(
            0, trigger, sisterA,
            Scopes(source: sisterA, target: sisterB));
        res.AssertSucceeded($"EraMatEvents 0:{trigger}");
    }

    [Test]
    public void MatEvents_CatharsisterMarfas_All4Sisters()
    {
        var martha = EraDuelEventAuditHarness.CreateActor("Martha", isMale: false);
        var elis = EraDuelEventAuditHarness.CreateActor("Elis", isMale: false);
        var stella = EraDuelEventAuditHarness.CreateActor("Stella", isMale: false);
        var sophia = EraDuelEventAuditHarness.CreateActor("Sophia", isMale: false);
        var irene = EraDuelEventAuditHarness.CreateActor("Irene", isMale: false);
        var scopes = Scopes(source: martha);
        scopes["matSister0"] = new List<Character_Trainable> { elis };
        scopes["matSister1"] = new List<Character_Trainable> { stella };
        scopes["matSister2"] = new List<Character_Trainable> { sophia };
        scopes["matSister3"] = new List<Character_Trainable> { irene };
        var res = EraDuelEventAuditHarness.RunDuelEvent(
            0, "mat_catharsister_marfas", martha, scopes,
            extraAppend: Extra(
                ("matSister0Ready", "1"),
                ("matSister1Ready", "1"),
                ("matSister2Ready", "1"),
                ("matSister3Ready", "1")));
        res.AssertSucceeded("EraMatEvents 0:mat_catharsister_marfas (4 sisters)");
    }

    [TestCase("0", false)]
    [TestCase("1", false)]
    [TestCase("2", false)]
    [TestCase("0", true)]
    public void MatEvents_GenericMF_All3Arms_MaleAndFutanari(string arm, bool futanariDoer)
    {
        var doer = EraDuelEventAuditHarness.CreateActor(futanariDoer ? "FutaDoer" : "MaleDoer",
            isMale: !futanariDoer, futanari: futanariDoer);
        var receiver = EraDuelEventAuditHarness.CreateActor("FemaleRecv", isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(
            0, "mat_generic_mf", doer,
            Scopes(source: doer, target: receiver),
            extraAppend: Extra(("duelRandom3", arm)));
        res.AssertSucceeded($"EraMatEvents 0:mat_generic_mf arm={arm} futa={futanariDoer}");
    }

    [TestCase("0")]
    [TestCase("1")]
    [TestCase("2")]
    public void MatEvents_GenericFF_All3Arms(string arm)
    {
        var f1 = EraDuelEventAuditHarness.CreateActor("FemaleA", isMale: false);
        var f2 = EraDuelEventAuditHarness.CreateActor("FemaleB", isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(
            0, "mat_generic_ff", f1,
            Scopes(source: f1, target: f2),
            extraAppend: Extra(("duelRandom3", arm)));
        res.AssertSucceeded($"EraMatEvents 0:mat_generic_ff arm={arm}");
    }

    [TestCase("0")]
    [TestCase("1")]
    public void MatEvents_GenericMM_All2Arms(string arm)
    {
        var m1 = EraDuelEventAuditHarness.CreateActor("MaleA", isMale: true);
        var m2 = EraDuelEventAuditHarness.CreateActor("MaleB", isMale: true);
        var res = EraDuelEventAuditHarness.RunDuelEvent(
            0, "mat_generic_mm", m1,
            Scopes(source: m1, target: m2),
            extraAppend: Extra(("duelRandom2", arm)));
        res.AssertSucceeded($"EraMatEvents 0:mat_generic_mm arm={arm}");
    }

    // =========================================================================
    // 3. Lua Trigger Scenarios: EraNonEra
    // =========================================================================

    [Test]
    public void Lua_NonEra_CyberdarkHorn_24070_EquipEndPhase()
    {
        string lua = NonEraGenderHeader + @"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(41230939,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(45078193,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.ReloadFieldEnd()
";
        bool summoned = false, ended = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (p.Player == 0)
                {
                    if (!summoned && p.Summonable.Count > 0) { summoned = true; return p.Summon(0); }
                    if (!ended && p.CanEndPhase) { ended = true; return p.EndPhase(); }
                }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:24070:equip", out var hit),
            "Cyberdark Horn (41230939) End Phase with equipped female Dragon must emit duel:24070:equip");
        Assert.AreEqual(45078193, hit.FirstTarget);
    }

    [Test]
    public void Lua_NonEra_Coaches_51652_And_51651_Squats()
    {
        // Coach King Giantrainer (30741334 -> 51652)
        string lua51652 = NonEraGenderHeader + @"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local xyz=Debug.AddCard(30741334,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
local mat=Debug.AddCard(46986414,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(45078193,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(46986414,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
local e=Effect.GlobalEffect()
e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
e:SetCode(EVENT_PHASE_START+PHASE_MAIN1)
e:SetCountLimit(1)
e:SetOperation(function() Duel.Overlay(xyz,Group.FromCards(mat)) end)
Duel.RegisterEffect(e,0)
";
        bool act51652 = false;
        var (_, hits51652) = EraDuelEventAuditHarness.RunLuaScenario(lua51652, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!act51652)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 30741334);
                    if (idx >= 0) { act51652 = true; return p.Activate(idx); }
                }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits51652, "duel:51652:squat_monster", out _), "51652 squat_monster");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits51652, "duel:51652:squat_owner", out _), "51652 squat_owner");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits51652, "duel:51652:squat_opponent", out _), "51652 squat_opponent");

        // CXyz Coach Lord Ultimatrainer (88754763 -> 51651) with Xyz material 30741334
        string lua51651 = NonEraGenderHeader + @"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local xyz=Debug.AddCard(88754763,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
local mat=Debug.AddCard(30741334,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(45078193,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(46986414,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
local e=Effect.GlobalEffect()
e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
e:SetCode(EVENT_PHASE_START+PHASE_MAIN1)
e:SetCountLimit(1)
e:SetOperation(function() Duel.Overlay(xyz,Group.FromCards(mat)) end)
Duel.RegisterEffect(e,0)
";
        bool act51651 = false;
        var (_, hits51651) = EraDuelEventAuditHarness.RunLuaScenario(lua51651, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!act51651)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 88754763);
                    if (idx >= 0) { act51651 = true; return p.Activate(idx); }
                }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits51651, "duel:51651:squat_monster", out _), "51651 squat_monster");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits51651, "duel:51651:squat_owner", out _), "51651 squat_owner");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits51651, "duel:51651:squat_opponent", out _), "51651 squat_opponent");
    }

    [Test]
    public void Lua_NonEra_AlienShocktrooper_27100_Capture_EndPhase_Overflow()
    {
        // Capture + End Phase reaction
        string luaCapture = NonEraGenderHeader + @"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(97127906,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(45078193,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
Era.InstallMaterialEvents()
";
        bool enteredBp = false, attacked = false, ended = false;
        var (_, hitsCap) = EraDuelEventAuditHarness.RunLuaScenario(luaCapture, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (p.Player == 0)
                {
                    if (!enteredBp && p.CanBattlePhase) { enteredBp = true; return p.BattlePhase(); }
                    if (!ended && p.CanEndPhase) { ended = true; return p.EndPhase(); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!attacked && p.Attackers.Count > 0) { attacked = true; return p.Attack(0); }
                if (p.CanEndPhase) { ended = true; return p.EndPhase(); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsCap, "duel:27100:capture", out var capHit),
            "Alien Shocktrooper battle destroy must emit duel:27100:capture");
        Assert.AreEqual(45078193, capHit.FirstTarget);
        bool hasEp = EraDuelEventAuditHarness.HasHit(hitsCap, "duel:27100:ep_assault", out _)
            || EraDuelEventAuditHarness.HasHit(hitsCap, "duel:27100:ep_ray", out _)
            || EraDuelEventAuditHarness.HasHit(hitsCap, "duel:27100:ep_birth", out _)
            || EraDuelEventAuditHarness.HasHit(hitsCap, "duel:27100:ep_drink", out _);
        Assert.IsTrue(hasEp, "Alien Shocktrooper End Phase with captured female in SZone must emit an ep_* trigger");

        // Overflow (all 5 SZone slots occupied)
        string luaOverflow = NonEraGenderHeader + @"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(97127906,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(45078193,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
for i=0,4 do Debug.AddCard(38761908,0,0,LOCATION_SZONE,i,POS_FACEDOWN) end
Debug.ReloadFieldEnd()
Era.InstallMaterialEvents()
";
        enteredBp = false; attacked = false;
        var (_, hitsOver) = EraDuelEventAuditHarness.RunLuaScenario(luaOverflow, (p, _) =>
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
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsOver, "duel:27100:overflow", out var overHit),
            "Alien Shocktrooper battle destroy with full SZone must emit duel:27100:overflow");
        Assert.AreEqual(45078193, overHit.FirstTarget);
    }

    [Test]
    public void Lua_NonEra_CosmicHorrorGangiel_27106_Tribute_And_Counter()
    {
        // P0 steals opponent-owned female (45078193) with Brain Control (87910978) -> 1-tribute summon 51192573 -> activate A-Counter
        string lua = NonEraGenderHeader + @"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(51192573,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(87910978,0,0,LOCATION_HAND,1,POS_FACEUP)
Debug.AddCard(45078193,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        bool stole = false, summoned = false, activated = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!stole)
                {
                    int bcIdx = EraDuelEventAuditHarness.FindAct(p, 87910978);
                    if (bcIdx >= 0) { stole = true; return p.Activate(bcIdx); }
                }
                if (!summoned && p.Summonable.Count > 0) { summoned = true; return p.Summon(0); }
                if (!activated)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 51192573);
                    if (idx >= 0) { activated = true; return p.Activate(idx); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectCard)
            {
                if (!summoned)
                {
                    for (int i = 0; i < p.Cards.Count; i++)
                        if (p.Cards[i].Card.Code == 45078193) return p.Select(new[] { i });
                }
                else
                {
                    for (int i = 0; i < p.Cards.Count; i++)
                        if (p.Cards[i].Card.Code == 38033121) return p.Select(new[] { i });
                }
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:27106:tribute", out var tribHit),
            "Cosmic Horror Gangi'el 1-tribute summon must emit duel:27106:tribute");
        Assert.AreEqual(45078193, tribHit.FirstTarget);
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:27106:counter", out var cntHit),
            "Cosmic Horror Gangi'el A-Counter effect must emit duel:27106:counter");
        Assert.AreEqual(38033121, cntHit.FirstTarget);
    }

    [Test]
    public void Lua_NonEra_ViserDes_28060_ByserShock_28061_Attacks()
    {
        // Both Viser Des (500 ATK) and Byser Shock (800 ATK) attack Dark Magician Girl (2000 ATK) -> both trigger torture_monster
        string lua = NonEraGenderHeader + @"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(56043446,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(17597059,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        bool enteredBp = false;
        var (_, hitsMon) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!enteredBp && p.CanBattlePhase) { enteredBp = true; return p.BattlePhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (p.Attackers.Count > 0) return p.Attack(0);
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsMon, "duel:28060:torture_monster", out _), "28060 torture_monster");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsMon, "duel:28061:torture_monster", out _), "28061 torture_monster");

        // Direct attacks
        string luaDirect = NonEraGenderHeader + @"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(56043446,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(17597059,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        enteredBp = false;
        var (_, hitsDir) = EraDuelEventAuditHarness.RunLuaScenario(luaDirect, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!enteredBp && p.CanBattlePhase) { enteredBp = true; return p.BattlePhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (p.Attackers.Count > 0) return p.Attack(0);
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsDir, "duel:28060:torture_opponent", out _), "28060 torture_opponent");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsDir, "duel:28061:torture_opponent", out _), "28061 torture_opponent");
    }

    [Test]
    public void Lua_NonEra_HoldingArms_28062_And_HoldingLegs_28063_Bind_EndPhase()
    {
        // Holding Arms (43730887 -> 28062)
        string luaArms = NonEraGenderHeader + @"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(43730887,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(45078193,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        bool summoned = false, ended = false;
        var (_, hitsArms) = EraDuelEventAuditHarness.RunLuaScenario(luaArms, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (p.Player == 0)
                {
                    if (!summoned && p.Summonable.Count > 0) { summoned = true; return p.Summon(0); }
                    if (!ended && p.CanEndPhase) { ended = true; return p.EndPhase(); }
                }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsArms, "duel:28062:bind", out _), "28062 bind");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsArms, "duel:28062:endPhase", out _), "28062 endPhase");

        // Holding Legs (70124586 -> 28063)
        string luaLegs = NonEraGenderHeader + @"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(70124586,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(38761908,1,1,LOCATION_SZONE,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        summoned = false; ended = false;
        var (_, hitsLegs) = EraDuelEventAuditHarness.RunLuaScenario(luaLegs, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (p.Player == 0)
                {
                    if (!summoned && p.Summonable.Count > 0) { summoned = true; return p.Summon(0); }
                    if (!ended && p.CanEndPhase) { ended = true; return p.EndPhase(); }
                }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsLegs, "duel:28063:bind", out _), "28063 bind");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsLegs, "duel:28063:endPhase", out _), "28063 endPhase");
    }

    [Test]
    public void Lua_NonEra_MorayNepenthes_32407_Swallow_And_Digest()
    {
        string lua = NonEraGenderHeader + @"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(22011689,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(45078193,1,1,LOCATION_MZONE,0,POS_FACEUP_DEFENSE)
Debug.ReloadFieldEnd()
";
        bool enteredBp = false, attacked = false, digested = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!enteredBp && p.CanBattlePhase) { enteredBp = true; return p.BattlePhase(); }
                if (!digested)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 22011689);
                    if (idx >= 0) { digested = true; return p.Activate(idx); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!attacked && p.Attackers.Count > 0) { attacked = true; return p.Attack(0); }
                if (p.CanMain2) return p.Main2();
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:32407:swallow", out var swHit), "32407 swallow");
        Assert.AreEqual(45078193, swHit.FirstTarget);
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:32407:digest", out var dgHit), "32407 digest");
        Assert.AreEqual(45078193, dgHit.FirstTarget);
    }

    [Test]
    public void Lua_NonEra_BrainController_33005_Dinomischus_35252_Millidith_36102()
    {
        // Brain Controller (44265115 -> 33005): pay LP cost via Brain Control (87910978) -> triggers e3
        string luaBrain = NonEraGenderHeader + @"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(44265115,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(87910978,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(45078193,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        bool actBrainCtrl = false;
        var (_, hitsBrain) = EraDuelEventAuditHarness.RunLuaScenario(luaBrain, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!actBrainCtrl)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 87910978);
                    if (idx >= 0) { actBrainCtrl = true; return p.Activate(idx); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectCard)
            {
                for (int i = 0; i < p.Cards.Count; i++)
                    if (p.Cards[i].Card.Code == 45078193) return p.Select(new[] { i });
            }
            if (p.Kind == OcgPromptKind.AnnounceNumber) return p.Choose(0);
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsBrain, "duel:33005:control", out _), "33005 control");

        // Paleozoic Dinomischus (38761908 -> 35252)
        string luaDino = NonEraGenderHeader + @"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(38761908,0,0,LOCATION_SZONE,0,POS_FACEDOWN)
Debug.AddCard(46986414,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(45078193,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        bool actDino = false;
        var (_, hitsDino) = EraDuelEventAuditHarness.RunLuaScenario(luaDino, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!actDino)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 38761908);
                    if (idx >= 0) { actDino = true; return p.Activate(idx); }
                }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsDino, "duel:35252:banish", out var dinoHit), "35252 banish");
        Assert.AreEqual(45078193, dinoHit.FirstTarget);

        // Worm Millidith (71315423 -> 36102): Flip Summon -> equips to opponent's female -> next Standby Phase emits burn
        string luaWorm = NonEraGenderHeader + @"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(71315423,0,0,LOCATION_MZONE,0,POS_FACEDOWN_DEFENSE)
Debug.AddCard(45078193,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(46986414,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        bool flipped = false, ended = false;
        var (_, hitsWorm) = EraDuelEventAuditHarness.RunLuaScenario(luaWorm, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (p.Player == 0)
                {
                    if (!flipped && p.Repositionable.Count > 0) { flipped = true; return p.Reposition(0); }
                    if (!ended && p.CanEndPhase) { ended = true; return p.EndPhase(); }
                }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsWorm, "duel:36102:burn", out var wormHit), "36102 burn");
        Assert.AreEqual(45078193, wormHit.FirstTarget);
    }

    [Test]
    public void Lua_NonEra_DMGMaxBurst_120021_Expose_And_120023_RobeRip()
    {
        // 120021 without 120023 -> End Phase emits endPhase_expose
        string luaExpose = NonEraGenderHeader + @"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(120021,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        bool ended = false;
        var (_, hitsExp) = EraDuelEventAuditHarness.RunLuaScenario(luaExpose, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (p.Player == 0 && !ended && p.CanEndPhase) { ended = true; return p.EndPhase(); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsExp, "duel:120021:endPhase_expose", out var expHit),
            "120021 without 120023 at End Phase must emit duel:120021:endPhase_expose");
        Assert.AreEqual(120021, expHit.FirstTarget);

        // 120023 protects 120021 twice (DEF 2000 -> 1000 -> 0 -> destroyed) -> emits robe_rip targeting 120021
        string luaRip = NonEraGenderHeader + @"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local dmg=Debug.AddCard(120021,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(120023,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
local e=Effect.GlobalEffect()
e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
e:SetCode(EVENT_PHASE_START+PHASE_MAIN1)
e:SetCountLimit(1)
e:SetOperation(function()
  Duel.Destroy(dmg,REASON_EFFECT)
  Duel.Destroy(dmg,REASON_EFFECT)
end)
Duel.RegisterEffect(e,0)
";
        var (_, hitsRip) = EraDuelEventAuditHarness.RunLuaScenario(luaRip, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand) return null;
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsRip, "duel:120023:robe_rip", out var ripHit),
            "120023 losing all DEF via destroy-replace must emit duel:120023:robe_rip");
        Assert.AreEqual(120021, ripHit.FirstTarget);
    }

    // =========================================================================
    // 4. Lua Trigger Scenarios: EraMatEvents (era.lua InstallMaterialEvents)
    // =========================================================================

    static string BuildMatSummonLua(int summonedCode, int[] matCodes, string summonTypeExpr,
        string genderTableLua, string eraTableLua)
    {
        var sb = new StringBuilder();
        sb.AppendLine("EraGenderTable=" + genderTableLua);
        sb.AppendLine("EraCardTable=" + eraTableLua);
        sb.AppendLine("Debug.SetAIName('Audit')");
        sb.AppendLine("Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)");
        sb.AppendLine("Debug.SetPlayerInfo(0,8000,0,0)");
        sb.AppendLine("Debug.SetPlayerInfo(1,8000,0,0)");
        sb.AppendLine($"Debug.AddCard({summonedCode},0,0,LOCATION_EXTRA,0,POS_FACEDOWN)");
        for (int i = 0; i < matCodes.Length; i++)
            sb.AppendLine($"Debug.AddCard({matCodes[i]},0,0,LOCATION_MZONE,{i},POS_FACEUP_ATTACK)");
        sb.AppendLine("Debug.ReloadFieldEnd()");
        sb.AppendLine("Era.InstallMaterialEvents()");
        sb.AppendLine("local e=Effect.GlobalEffect()");
        sb.AppendLine("e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)");
        sb.AppendLine("e:SetCode(EVENT_PHASE_START+PHASE_MAIN1)");
        sb.AppendLine("e:SetCountLimit(1)");
        sb.AppendLine("e:SetOperation(function()");
        sb.AppendLine("  local mg=Duel.GetFieldGroup(0,LOCATION_MZONE,0)");
        sb.AppendLine("  local ex=Duel.GetFieldGroup(0,LOCATION_EXTRA,0):GetFirst()");
        sb.AppendLine("  ex:SetMaterial(mg)");
        sb.AppendLine("  Duel.SendtoGrave(mg,REASON_EFFECT+REASON_MATERIAL+REASON_FUSION)");
        sb.AppendLine($"  Duel.SpecialSummon(ex,{summonTypeExpr},0,0,true,false,POS_FACEUP)");
        sb.AppendLine("end)");
        sb.AppendLine("Duel.RegisterEffect(e,0)");
        return sb.ToString();
    }

    [Test]
    public void Lua_MatEvents_SpecificTriggers()
    {
        // Pure Exosister Elis -> Mikailis
        var (_, hExo) = EraDuelEventAuditHarness.RunLuaScenario(
            BuildMatSummonLua(42741437, new[] { 16474916 }, "SUMMON_TYPE_XYZ",
                "{[16474916]=1,[42741437]=1}", "{}"),
            (p, _) => p.Kind == OcgPromptKind.IdleCommand ? (OcgReply?)null : EraDuelEventAuditHarness.DefaultSelect(p));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hExo, "duel:0:mat_exo_elis", out _), "mat_exo_elis");

        // E.R.A Crysister Elis -> Mikailis
        var (_, hCry) = EraDuelEventAuditHarness.RunLuaScenario(
            BuildMatSummonLua(42741437, new[] { 39780 }, "SUMMON_TYPE_XYZ",
                "{[39780]=1,[42741437]=1}", "{[39780]=true}"),
            (p, _) => p.Kind == OcgPromptKind.IdleCommand ? (OcgReply?)null : EraDuelEventAuditHarness.DefaultSelect(p));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hCry, "duel:0:mat_cry_elis", out _), "mat_cry_elis");

        // Albaz + Ecclesia -> SFW mat_albaz_ecclesia
        var (_, hAlbaz) = EraDuelEventAuditHarness.RunLuaScenario(
            BuildMatSummonLua(40418351, new[] { 68468459, 60303688 }, "SUMMON_TYPE_FUSION",
                "{[68468459]=2,[60303688]=1,[40418351]=0}", "{}"),
            (p, _) => p.Kind == OcgPromptKind.IdleCommand ? (OcgReply?)null : EraDuelEventAuditHarness.DefaultSelect(p));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hAlbaz, "duel:0:mat_albaz_ecclesia", out _), "mat_albaz_ecclesia");

        // Aluber + E.R.A Ecclesia (39630) -> NSFW mat_aluber_ecclesia_slave
        var (_, hSlave) = EraDuelEventAuditHarness.RunLuaScenario(
            BuildMatSummonLua(40418351, new[] { 62962630, 39630 }, "SUMMON_TYPE_FUSION",
                "{[62962630]=2,[39630]=1,[40418351]=0}", "{[39630]=true}"),
            (p, _) => p.Kind == OcgPromptKind.IdleCommand ? (OcgReply?)null : EraDuelEventAuditHarness.DefaultSelect(p));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hSlave, "duel:0:mat_aluber_ecclesia_slave", out var slaveHit),
            "mat_aluber_ecclesia_slave");
        Assert.AreEqual(62962630, slaveHit.Doer);
        Assert.AreEqual(39630, slaveHit.FirstTarget);

        // Catharsister Marfas (59783) with Crysister Martha (59780) + Elistella (59781) + Sophirene (59782)
        var (_, hMarfas) = EraDuelEventAuditHarness.RunLuaScenario(
            BuildMatSummonLua(59783, new[] { 59780, 59781, 59782 }, "SUMMON_TYPE_XYZ",
                "{[59780]=1,[59781]=1,[59782]=1,[59783]=1}", "{[59780]=true,[59781]=true,[59782]=true,[59783]=true}"),
            (p, _) => p.Kind == OcgPromptKind.IdleCommand ? (OcgReply?)null : EraDuelEventAuditHarness.DefaultSelect(p));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hMarfas, "duel:0:mat_catharsister_marfas", out var marfasHit),
            "mat_catharsister_marfas");
        Assert.AreEqual(4, marfasHit.TargetCount);
    }

    [Test]
    public void Lua_MatEvents_GenericFallbacks_MF_FF_MM()
    {
        // Generic MF: Dark Magician (46986414, Male) + Crysister Elis (39780, E.R.A Female)
        var (_, hMf) = EraDuelEventAuditHarness.RunLuaScenario(
            BuildMatSummonLua(40418351, new[] { 46986414, 39780 }, "SUMMON_TYPE_FUSION",
                "{[46986414]=2,[39780]=1,[40418351]=0}", "{[39780]=true}"),
            (p, _) => p.Kind == OcgPromptKind.IdleCommand ? (OcgReply?)null : EraDuelEventAuditHarness.DefaultSelect(p));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hMf, "duel:0:mat_generic_mf", out var mfHit), "mat_generic_mf");
        Assert.AreEqual(46986414, mfHit.Doer);
        Assert.AreEqual(39780, mfHit.FirstTarget);

        // Generic FF: Dark Magician Girl (38033121, Female) + Crysister Elis (39780, E.R.A Female)
        var (_, hFf) = EraDuelEventAuditHarness.RunLuaScenario(
            BuildMatSummonLua(40418351, new[] { 38033121, 39780 }, "SUMMON_TYPE_FUSION",
                "{[38033121]=1,[39780]=1,[40418351]=0}", "{[39780]=true}"),
            (p, _) => p.Kind == OcgPromptKind.IdleCommand ? (OcgReply?)null : EraDuelEventAuditHarness.DefaultSelect(p));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hFf, "duel:0:mat_generic_ff", out _), "mat_generic_ff");

        // Generic MM: Dark Magician (46986414, Male) + Alien Shocktrooper (97127906, Male) -> E.R.A summoned monster (59781)
        var (_, hMm) = EraDuelEventAuditHarness.RunLuaScenario(
            BuildMatSummonLua(59781, new[] { 46986414, 97127906 }, "SUMMON_TYPE_FUSION",
                "{[46986414]=2,[97127906]=2,[59781]=0}", "{[59781]=true}"),
            (p, _) => p.Kind == OcgPromptKind.IdleCommand ? (OcgReply?)null : EraDuelEventAuditHarness.DefaultSelect(p));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hMm, "duel:0:mat_generic_mm", out _), "mat_generic_mm");
    }
}
