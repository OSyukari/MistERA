using System;
using System.Collections.Generic;
using MistEra.Duels.Ocg;
using NUnit.Framework;

/// <summary>
/// End-to-end EditMode audit for EraMikanko (8 events), EraBranded (7 events), and EraDogmarra (13 events):
/// 1) Real EventManager + EventUtility + COM AP execution for all 28 events via EraDuelEventAuditHarness.RunDuelEvent.
/// 2) Real OcgDuel Lua trigger emission + COM polarity checks for every Era.Trigger card via EraDuelEventAuditHarness.RunLuaScenario.
/// </summary>
public class EraAudit_MikankoBrandedDogmarraChecks
{
    [TearDown]
    public void TearDown() => EraDuelEventAuditHarness.CleanupActors();

    static Dictionary<string, List<Character_Trainable>> Scopes(
        Character_Trainable owner = null,
        Character_Trainable opponent = null,
        Character_Trainable source = null,
        Character_Trainable target = null)
    {
        var map = new Dictionary<string, List<Character_Trainable>>();
        if (owner != null) map["duelOwner"] = new List<Character_Trainable> { owner };
        if (opponent != null) map["duelOpponent"] = new List<Character_Trainable> { opponent };
        if (source != null) map["duelSource"] = new List<Character_Trainable> { source };
        if (target != null) map["duelTargets"] = new List<Character_Trainable> { target };
        return map;
    }

    static Dictionary<string, List<string>> Extra(params (string key, string val)[] pairs)
    {
        var d = new Dictionary<string, List<string>>();
        foreach (var (k, v) in pairs) d[k] = new List<string> { v };
        return d;
    }

    // =========================================================================
    // 1. EraMikanko (8 events) - Real Event + COM AP Execution
    // =========================================================================

    [Test]
    public void Mikanko_79500_Activate_ExecutesAllStagesAndCalms()
    {
        var master = EraDuelEventAuditHarness.CreateActor("Master", isMale: true);
        var mikanko = EraDuelEventAuditHarness.CreateActor("HaRe", isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(79500, "activate", master,
            Scopes(owner: master, target: mikanko));
        res.AssertSucceeded("EraMikanko 79500:activate");
    }

    [Test]
    public void Mikanko_79500_Ritual_ExecutesCowgirl()
    {
        var master = EraDuelEventAuditHarness.CreateActor("Master", isMale: true);
        var mikanko = EraDuelEventAuditHarness.CreateActor("NiNi", isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(79500, "ritual", master,
            Scopes(owner: master, target: mikanko));
        res.AssertSucceeded("EraMikanko 79500:ritual");
    }

    [Test]
    public void Mikanko_79500_Activate_PlayerDuelCopy_NoPermissionAbortAndNoPlayerKojo()
    {
        var playerCopy = EraDuelEventAuditHarness.CreatePlayerDuelCopy("John");
        var mikanko = EraDuelEventAuditHarness.CreateActor("HuLi", isMale: false);

        var res = EraDuelEventAuditHarness.RunDuelEvent(79500, "activate", playerCopy,
            Scopes(owner: playerCopy, target: mikanko));
        res.AssertSucceeded("EraMikanko 79500:activate (Player duel copy + fertile female without unprotected permission)");

        foreach (var line in res.Lines)
        {
            Assert.IsFalse(line != null && line.Contains("failed to execute"),
                "Forced duel sex must not abort on SoftEvent permission demand: " + line);
            Assert.IsFalse(line != null && line.Contains("John软着声音"),
                "Player duel copy must not emit NPC kojo when narrative subject is NPC: " + line);
        }
    }

    [Test]
    public void Mikanko_79500_Activate_PlayerAsTarget_AllowsPlayerKojo()
    {
        var npcMaster = EraDuelEventAuditHarness.CreateActor("EnemyMaster", isMale: true);
        var playerVictim = EraDuelEventAuditHarness.CreatePlayerDuelCopy("Jane");
        playerVictim.Body.ApplyDuelGender("Female");

        var res = EraDuelEventAuditHarness.RunDuelEvent(79500, "activate", npcMaster,
            Scopes(owner: npcMaster, target: playerVictim));
        res.AssertSucceeded("EraMikanko 79500:activate (Player duel copy as targeted narrative subject)");
    }

    [Test]
    public void Mikanko_79500_Capture_ExecutesFullAssaultCowgirlAndCleanup()
    {
        var master = EraDuelEventAuditHarness.CreateActor("Master", isMale: true);
        var helper = EraDuelEventAuditHarness.CreateActor("HaRe", isMale: false);
        var captive = EraDuelEventAuditHarness.CreateActor("Captive", isMale: false);

        var res = EraDuelEventAuditHarness.RunDuelEvent(79500, "capture", master,
            Scopes(owner: master, source: helper, target: captive),
            extraAppend: Extra(("mikankoCleanup", "1")));
        res.AssertSucceeded("EraMikanko 79500:capture (with cleanup)");
    }

    [Test]
    public void Mikanko_79501_Standby_NarrationCompletes()
    {
        var master = EraDuelEventAuditHarness.CreateActor("Master", isMale: true);
        var mikanko = EraDuelEventAuditHarness.CreateActor("HuLi", isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(79501, "standby", master,
            Scopes(owner: master, target: mikanko));
        res.AssertSucceeded("EraMikanko 79501:standby");
    }

    [Test]
    public void Mikanko_79503_Harvest_ExecutesCowgirl()
    {
        var master = EraDuelEventAuditHarness.CreateActor("Master", isMale: true);
        var dancer = EraDuelEventAuditHarness.CreateActor("HaRe", isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(79503, "harvest", master,
            Scopes(owner: master, target: dancer));
        res.AssertSucceeded("EraMikanko 79503:harvest");
    }

    [Test]
    public void Mikanko_79504_Ritual_ExecutesFullAssaultAndCowgirl()
    {
        var master = EraDuelEventAuditHarness.CreateActor("Master", isMale: true);
        var ohime = EraDuelEventAuditHarness.CreateActor("Ohime", isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(79504, "ritual", master,
            Scopes(owner: master, target: ohime));
        res.AssertSucceeded("EraMikanko 79504:ritual");
    }

    [Test]
    public void Mikanko_99500_Dance_NarrationCompletes()
    {
        var master = EraDuelEventAuditHarness.CreateActor("Master", isMale: true);
        var mikanko = EraDuelEventAuditHarness.CreateActor("HaRe", isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(99500, "dance", master,
            Scopes(owner: master, target: mikanko));
        res.AssertSucceeded("EraMikanko 99500:dance");
    }

    [Test]
    public void Mikanko_99500_Ohime_ExecutesMasturbateAndCowgirl()
    {
        var master = EraDuelEventAuditHarness.CreateActor("Master", isMale: true);
        var ohime = EraDuelEventAuditHarness.CreateActor("Ohime", isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(99500, "ohime", master,
            Scopes(owner: master, target: ohime));
        res.AssertSucceeded("EraMikanko 99500:ohime");
    }

    // =========================================================================
    // 2. EraBranded (7 events) - Real Event + COM AP Execution
    // =========================================================================

    [Test]
    public void Branded_39630_Equip_ExecutesOralAndPaizuri()
    {
        var ecclesia = EraDuelEventAuditHarness.CreateActor("Ecclesia", isMale: false);
        var aluber = EraDuelEventAuditHarness.CreateActor("Aluber", isMale: true);
        var res = EraDuelEventAuditHarness.RunDuelEvent(39630, "equip", ecclesia,
            Scopes(source: ecclesia, target: aluber));
        res.AssertSucceeded("EraBranded 39630:equip");
    }

    [Test]
    public void Branded_59740_Reaction_ExecutesPairedCaress()
    {
        var aluber = EraDuelEventAuditHarness.CreateActor("Aluber", isMale: true);
        var saint = EraDuelEventAuditHarness.CreateActor("Ecclesia", isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(59740, "reaction", aluber,
            Scopes(source: aluber, target: saint));
        res.AssertSucceeded("EraBranded 59740:reaction");
    }

    [Test]
    public void Branded_39633_Place_ExecutesMissionary()
    {
        var ferrijit = EraDuelEventAuditHarness.CreateActor("Ferrijit", isMale: false);
        var male = EraDuelEventAuditHarness.CreateActor("Aluber", isMale: true);
        var res = EraDuelEventAuditHarness.RunDuelEvent(39633, "place", ferrijit,
            Scopes(source: ferrijit, target: male));
        res.AssertSucceeded("EraBranded 39633:place");
    }

    [Test]
    public void Branded_39633_Birth_ExecutesContractionAndDelivery()
    {
        var ferrijit = EraDuelEventAuditHarness.CreateActor("Ferrijit", isMale: false);
        var res1 = EraDuelEventAuditHarness.RunDuelEvent(39633, "birth", ferrijit,
            Scopes(target: ferrijit), extraAppend: Extra(("duelCounters", "1")));
        res1.AssertSucceeded("EraBranded 39633:birth (counters=1)");

        var res0 = EraDuelEventAuditHarness.RunDuelEvent(39633, "birth", ferrijit,
            Scopes(target: ferrijit), extraAppend: Extra(("duelCounters", "0")));
        res0.AssertSucceeded("EraBranded 39633:birth (counters=0 exhausted)");
    }

    [Test]
    public void Branded_39634_Seed_ExecutesMissionary()
    {
        var kitt = EraDuelEventAuditHarness.CreateActor("Kitt", isMale: false);
        var male = EraDuelEventAuditHarness.CreateActor("Aluber", isMale: true);
        var res = EraDuelEventAuditHarness.RunDuelEvent(39634, "seed", kitt,
            Scopes(source: kitt, target: male));
        res.AssertSucceeded("EraBranded 39634:seed");
    }

    [Test]
    public void Branded_39634_Birth_ExecutesContractionAndDelivery()
    {
        var kitt = EraDuelEventAuditHarness.CreateActor("Kitt", isMale: false);
        var res1 = EraDuelEventAuditHarness.RunDuelEvent(39634, "birth", kitt,
            Scopes(target: kitt), extraAppend: Extra(("duelCounters", "1")));
        res1.AssertSucceeded("EraBranded 39634:birth (counters=1)");

        var res0 = EraDuelEventAuditHarness.RunDuelEvent(39634, "birth", kitt,
            Scopes(target: kitt), extraAppend: Extra(("duelCounters", "0")));
        res0.AssertSucceeded("EraBranded 39634:birth (counters=0 exhausted)");
    }

    [Test]
    public void Branded_79779_Feed_ExecutesVaginalAssault()
    {
        var ferrijit = EraDuelEventAuditHarness.CreateActor("Ferrijit", isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(79779, "feed", ferrijit,
            Scopes(target: ferrijit));
        res.AssertSucceeded("EraBranded 79779:feed");
    }

    // =========================================================================
    // 3. EraDogmarra (13 events) - Real Event + COM AP Execution
    // =========================================================================

    [Test]
    public void Dogmarra_39770_Reclaim_ExecutesVaginalAssault()
    {
        var female = EraDuelEventAuditHarness.CreateActor("Captive", isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(39770, "reclaim", female,
            Scopes(target: female));
        res.AssertSucceeded("EraDogmarra 39770:reclaim");
    }

    [Test]
    public void Dogmarra_39771_Reclaim_ExecutesLivingPart()
    {
        var female = EraDuelEventAuditHarness.CreateActor("Captive", isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(39771, "reclaim", female,
            Scopes(target: female));
        res.AssertSucceeded("EraDogmarra 39771:reclaim");
    }

    [Test]
    public void Dogmarra_39772_Purge_ExecutesFullAssault()
    {
        var female = EraDuelEventAuditHarness.CreateActor("ExCaptive", isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(39772, "purge", female,
            Scopes(target: female));
        res.AssertSucceeded("EraDogmarra 39772:purge");
    }

    [Test]
    public void Dogmarra_39774_CallPet_ExecutesPairedAction()
    {
        var ecclesia = EraDuelEventAuditHarness.CreateActor("Ecclesia", isMale: false);
        var maleMaster = EraDuelEventAuditHarness.CreateActor("MaleMaster", isMale: true);
        var resMale = EraDuelEventAuditHarness.RunDuelEvent(39774, "callPet", ecclesia,
            Scopes(owner: maleMaster, source: ecclesia));
        resMale.AssertSucceeded("EraDogmarra 39774:callPet (male master)");

        var femMaster = EraDuelEventAuditHarness.CreateActor("FemMaster", isMale: false);
        var resFem = EraDuelEventAuditHarness.RunDuelEvent(39774, "callPet", ecclesia,
            Scopes(owner: femMaster, source: ecclesia));
        resFem.AssertSucceeded("EraDogmarra 39774:callPet (female master -> caress)");
    }

    [Test]
    public void Dogmarra_39775_Knight_ExecutesOralOrCowgirl()
    {
        var fleur = EraDuelEventAuditHarness.CreateActor("Fleurdelis", isMale: false);
        var master = EraDuelEventAuditHarness.CreateActor("Master", isMale: true);
        var res = EraDuelEventAuditHarness.RunDuelEvent(39775, "knight", fleur,
            Scopes(owner: master, source: fleur));
        res.AssertSucceeded("EraDogmarra 39775:knight");
    }

    [Test]
    public void Dogmarra_39776_Convert_ExecutesSoloAction()
    {
        var albaz = EraDuelEventAuditHarness.CreateActor("Albaz", isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(39776, "convert", albaz,
            Scopes(target: albaz));
        res.AssertSucceeded("EraDogmarra 39776:convert");
    }

    [Test]
    public void Dogmarra_59774_EndPhase_ExecutesMaleAndFemaleMasterBranches()
    {
        var quem = EraDuelEventAuditHarness.CreateActor("Quem", isMale: false);
        var maleMaster = EraDuelEventAuditHarness.CreateActor("MaleMaster", isMale: true);
        var resMale = EraDuelEventAuditHarness.RunDuelEvent(59774, "endPhase", quem,
            Scopes(owner: maleMaster, source: quem));
        resMale.AssertSucceeded("EraDogmarra 59774:endPhase (male master)");

        var femMaster = EraDuelEventAuditHarness.CreateActor("FemMaster", isMale: false);
        var resFem = EraDuelEventAuditHarness.RunDuelEvent(59774, "endPhase", quem,
            Scopes(owner: femMaster, source: quem));
        resFem.AssertSucceeded("EraDogmarra 59774:endPhase (female master -> kiss_caress)");
    }

    [Test]
    public void Dogmarra_59775_EndPhasePet_ExecutesHandjob()
    {
        var ecclesia = EraDuelEventAuditHarness.CreateActor("Ecclesia", isMale: false);
        var albaz = EraDuelEventAuditHarness.CreateActor("Albaz", isMale: true);
        var res = EraDuelEventAuditHarness.RunDuelEvent(59775, "endPhase_pet", ecclesia,
            Scopes(source: ecclesia, target: albaz));
        res.AssertSucceeded("EraDogmarra 59775:endPhase_pet");
    }

    [Test]
    public void Dogmarra_59775_EndPhaseMaster_ExecutesOral()
    {
        var ecclesia = EraDuelEventAuditHarness.CreateActor("Ecclesia", isMale: false);
        var master = EraDuelEventAuditHarness.CreateActor("Master", isMale: true);
        var res = EraDuelEventAuditHarness.RunDuelEvent(59775, "endPhase_master", ecclesia,
            Scopes(owner: master, source: ecclesia));
        res.AssertSucceeded("EraDogmarra 59775:endPhase_master");
    }

    [Test]
    public void Dogmarra_79775_Ritual_ExecutesFullAssault()
    {
        var tributed = EraDuelEventAuditHarness.CreateActor("TributedFemale", isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(79775, "ritual", tributed,
            Scopes(target: tributed));
        res.AssertSucceeded("EraDogmarra 79775:ritual");
    }

    [Test]
    public void Dogmarra_79777_Transfer_ExecutesFullAssault()
    {
        var captured = EraDuelEventAuditHarness.CreateActor("CapturedFemale", isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(79777, "transfer", captured,
            Scopes(target: captured));
        res.AssertSucceeded("EraDogmarra 79777:transfer");
    }

    [Test]
    public void Dogmarra_99770_Negate_ExecutesPairedAndSoloBranches()
    {
        var tributed = EraDuelEventAuditHarness.CreateActor("TributedFemale", isMale: false);
        var negatedMale = EraDuelEventAuditHarness.CreateActor("NegatedMale", isMale: true);

        var resPaired = EraDuelEventAuditHarness.RunDuelEvent(99770, "negate", tributed,
            Scopes(source: negatedMale, target: tributed));
        resPaired.AssertSucceeded("EraDogmarra 99770:negate (paired)");

        var resSolo = EraDuelEventAuditHarness.RunDuelEvent(99770, "negate", tributed,
            Scopes(target: tributed));
        resSolo.AssertSucceeded("EraDogmarra 99770:negate (solo)");
    }

    [Test]
    public void Dogmarra_99771_Inspect_ExecutesHandAndAllBranches()
    {
        var captive = EraDuelEventAuditHarness.CreateActor("Captive", isMale: false);

        var resHand = EraDuelEventAuditHarness.RunDuelEvent(99771, "inspect", captive,
            Scopes(target: captive), extraAppend: Extra(("duelCounters", "1")));
        resHand.AssertSucceeded("EraDogmarra 99771:inspect (hand)");

        var resAll = EraDuelEventAuditHarness.RunDuelEvent(99771, "inspect", captive,
            Scopes(target: captive), extraAppend: Extra(("duelCounters", "2")));
        resAll.AssertSucceeded("EraDogmarra 99771:inspect (all)");
    }

    // =========================================================================
    // 4. Lua Trigger Scenarios (OcgDuel + Stage.Notify + COM Polarity)
    // =========================================================================

    const string LuaHeader = @"
EraGenderTable={
  [18377261]=1,[54862960]=1,[6327734]=1,[81260679]=1,[75771170]=1,
  [39630]=1,[59740]=2,[39633]=1,[39634]=1,[62962630]=2,[68468459]=2,
  [39770]=2,[39772]=2,[39773]=1,[39774]=1,[39775]=1,[39776]=2,
  [59773]=1,[59774]=1,[59775]=1
}
EraCardTable={
  [79500]=true,[79501]=true,[79503]=true,[79504]=true,[99500]=true,
  [39630]=true,[59740]=true,[39633]=true,[39634]=true,[79779]=true,
  [39770]=true,[39771]=true,[39772]=true,[39773]=true,[39774]=true,
  [39775]=true,[39776]=true,[59773]=true,[59774]=true,[59775]=true,
  [79775]=true,[79777]=true,[99770]=true,[99771]=true
}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function m(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_MZONE,seq or 0,pos or POS_FACEUP_ATTACK,true) end
local function s(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,seq or 0,pos or POS_FACEUP,true) end
local function f(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,5,POS_FACEUP,true) end
local function g(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_GRAVE,0,POS_FACEUP,true) end
local function r(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_REMOVED,0,POS_FACEUP,true) end
local function d(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_DECK,0,POS_FACEDOWN) end
local function h(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_HAND,0,POS_FACEUP) end
local function x(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_EXTRA,0,POS_FACEDOWN) end
";

    static Func<OcgPrompt, int, OcgReply?> RunCommands(params Func<OcgPrompt, OcgReply?>[] idleSteps)
    {
        int idx = 0;
        return (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand || p.Kind == OcgPromptKind.BattleCommand)
            {
                if (idx >= idleSteps.Length) return null;
                return idleSteps[idx++](p);
            }
            if (p.Kind == OcgPromptKind.SelectSum)
            {
                var sum = new List<int>();
                return p.TryFindSum(sum) ? p.Select(sum) : p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        };
    }

    static Func<OcgPrompt, OcgReply?> Act(uint code) => p =>
    {
        int i = EraDuelEventAuditHarness.FindAct(p, code);
        Assert.GreaterOrEqual(i, 0, $"Expected activatable card {code}");
        return p.Activate(i);
    };

    // --- EraMikanko Lua Triggers ---

    [Test]
    public void Lua_Mikanko_79500_Activate_FiresTrigger()
    {
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(
            LuaHeader + "h(79500) h(81260679) d(18377261)\nDebug.ReloadFieldEnd()",
            RunCommands(Act(79500)));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79500:activate", out _));
    }

    [Test]
    public void Lua_Mikanko_79500_RitualAndCapture_FireTriggers()
    {
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(
            LuaHeader + "f(79500) m(18377261,0,0) m(39774,0,1)\nDebug.ReloadFieldEnd()",
            RunCommands(Act(79500), p => p.BattlePhase(), p => p.Attack(0)));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79500:ritual", out _));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79500:capture", out _));
    }

    [Test]
    public void Lua_Mikanko_79501_Standby_FiresTrigger()
    {
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(
            LuaHeader + "s(79501,0,0) m(18377261,0,0) d(18377261,0) d(18377261,1)\nDebug.ReloadFieldEnd()",
            RunCommands(p => p.EndPhase()));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79501:standby", out _));
    }

    [Test]
    public void Lua_Mikanko_79503_Harvest_FiresTrigger()
    {
        bool activated = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(
            LuaHeader + "m(18377261,0,0) m(39774,0,1) h(79503)\nDebug.ReloadFieldEnd()",
            (p, _) =>
            {
                if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
                if (p.Kind == OcgPromptKind.IdleCommand)
                {
                    if (!activated)
                    {
                        activated = true;
                        return Act(79503)(p);
                    }
                    return null;
                }
                return EraDuelEventAuditHarness.DefaultSelect(p);
            });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79503:harvest", out _));
    }

    [Test]
    public void Lua_Mikanko_79504_Ritual_FiresTrigger()
    {
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(
            LuaHeader + "r(81260679) h(79504) h(32731036)\nDebug.ReloadFieldEnd()",
            RunCommands(Act(79504)));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79504:ritual", out _));
    }

    [Test]
    public void Lua_Mikanko_99500_DanceAndOhime_FireTriggers()
    {
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(
            LuaHeader + "s(99500,0,0,POS_FACEDOWN) m(18377261,0,0) r(81260679,0) d(18377261,0) d(18377261,1)\nDebug.ReloadFieldEnd()",
            RunCommands(p => p.EndPhase(), p => p.EndPhase()));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:99500:dance", out _));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:99500:ohime", out _));
    }

    // --- EraBranded Lua Triggers ---

    [Test]
    public void Lua_Branded_39630_Equip_FiresTrigger()
    {
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(
            LuaHeader + "h(39630) d(68468459) d(62962630)\nDebug.ReloadFieldEnd()",
            RunCommands(Act(39630)));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39630:equip", out _));
    }

    [Test]
    public void Lua_Branded_59740_Reaction_FiresTrigger()
    {
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(
            LuaHeader + "m(59740,0,0) d(39630,0) d(39774,1)\nDebug.ReloadFieldEnd()",
            RunCommands(p => p.EndPhase()));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59740:reaction", out _));
    }

    [Test]
    public void Lua_Branded_39633_PlaceAndBirth_FireTriggers()
    {
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(
            LuaHeader + "h(39633) m(68468459,0,0) d(6637331)\nDebug.ReloadFieldEnd()",
            RunCommands(Act(39633)));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39633:place", out _));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39633:birth", out _));
    }

    [Test]
    public void Lua_Branded_39634_SeedAndBirth_FireTriggers()
    {
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(
            LuaHeader + "h(39634) m(68468459,0,0) d(6637331) d(6637331)\nDebug.ReloadFieldEnd()",
            RunCommands(Act(39634)));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39634:seed", out _));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39634:birth", out _));
    }

    [Test]
    public void Lua_Branded_79779_Feed_FiresTrigger()
    {
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(
            LuaHeader + "h(39633) s(79779,0,0)\nDebug.ReloadFieldEnd()",
            RunCommands(Act(39633), Act(79779)));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79779:feed", out _));
    }

    // --- EraDogmarra Lua Triggers ---

    [Test]
    public void Lua_Dogmarra_39770_Reclaim_FiresTrigger()
    {
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(
            LuaHeader + "m(39770,0,0) g(39774,0) d(39774,0) d(39774,1)\nDebug.ReloadFieldEnd()",
            RunCommands(p => p.EndPhase(), p => p.EndPhase()));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39770:reclaim", out _));
    }

    [Test]
    public void Lua_Dogmarra_39771_Reclaim_FiresTrigger()
    {
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(
            LuaHeader + "m(39771,0,0) g(18377261,0)\nDebug.ReloadFieldEnd()",
            RunCommands(Act(39771)));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39771:reclaim", out _));
    }

    [Test]
    public void Lua_Dogmarra_39772_Purge_FiresTrigger()
    {
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(
            LuaHeader + "m(39772,0,0) h(5318639,1) x(59773,1)\nDebug.ReloadFieldEnd()",
            RunCommands(Act(39772)));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39772:purge", out _));
    }

    [Test]
    public void Lua_Dogmarra_39774_CallPet_FiresTrigger()
    {
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(
            LuaHeader + "h(39774) d(39776) m(62962630,0,1)\nDebug.ReloadFieldEnd()",
            RunCommands(Act(39774)));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39774:callPet", out _));
    }

    [Test]
    public void Lua_Dogmarra_39775_Knight_FiresTrigger()
    {
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(
            LuaHeader + "h(39775) m(62962630,0,1)\nDebug.ReloadFieldEnd()",
            RunCommands(Act(39775)));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39775:knight", out _));
    }

    [Test]
    public void Lua_Dogmarra_39776_Convert_FiresTrigger()
    {
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(
            LuaHeader + "m(39776,0,0) m(39774,1,0) x(59775,0)\nDebug.ReloadFieldEnd()",
            RunCommands(Act(39776)));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39776:convert", out _));
    }

    [Test]
    public void Lua_Dogmarra_59774_EndPhase_FiresTrigger()
    {
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(
            LuaHeader + "m(59774,0,0) d(39774,0) d(39774,1)\nDebug.ReloadFieldEnd()",
            RunCommands(p => p.EndPhase()));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59774:endPhase", out _));
    }

    [Test]
    public void Lua_Dogmarra_59775_EndPhasePetAndMaster_FireTriggers()
    {
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(
            LuaHeader + "m(59775,0,0) g(68468459,0) d(39774,0) d(39774,1)\nDebug.ReloadFieldEnd()",
            RunCommands(p => p.EndPhase()));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59775:endPhase_pet", out _));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59775:endPhase_master", out _));
    }

    [Test]
    public void Lua_Dogmarra_79775_Ritual_FiresTrigger()
    {
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(
            LuaHeader + "h(79775) h(39770) m(39774,0,0)\nDebug.ReloadFieldEnd()",
            RunCommands(Act(79775)));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79775:ritual", out _));
    }

    [Test]
    public void Lua_Dogmarra_79777_Transfer_FiresTrigger()
    {
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(
            LuaHeader + "s(79777,0,0) h(39774,0) m(39773,0,1)\nDebug.ReloadFieldEnd()",
            RunCommands(Act(79777)));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79777:transfer", out _));
    }

    [Test]
    public void Lua_Dogmarra_99770_Negate_FiresTrigger()
    {
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(
            LuaHeader + "s(99770,0,0) m(39774,0,0) m(39771,0,1) d(39774,0) d(39774,1)\nDebug.ReloadFieldEnd()",
            RunCommands(p => p.EndPhase(), Act(39771)));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:99770:negate", out _));
    }

    [Test]
    public void Lua_Dogmarra_99771_Inspect_FiresTrigger()
    {
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(
            LuaHeader + "s(99771,0,0,POS_FACEDOWN) g(39774,1) d(39774,0) d(39774,1)\nDebug.ReloadFieldEnd()",
            RunCommands(p => p.EndPhase()));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:99771:inspect", out _));
    }
}
