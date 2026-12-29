using System;
using System.Collections.Generic;
using MistEra.Duels.Ocg;
using NUnit.Framework;

/// <summary>
/// End-to-end EditMode audit tests for EraArgostars (3 events) and EraDragonmaid (26 events):
/// 1) Exercises every single duel event via EraDuelEventAuditHarness.RunDuelEvent + AssertSucceeded,
///    verifying eligibility, interactive menus, fallback paths, and real COM AP execution.
/// 2) Runs OcgDuel Lua scenarios via EraDuelEventAuditHarness.RunLuaScenario verifying every
///    Lua Era.Trigger call emits Stage.Notify("duel:<id>:<trigger>", ...) with valid AP polarity.
/// </summary>
public class EraAudit_ArgostarsDragonmaidChecks
{
    const string GenderHeader = "EraGenderTable={[59596]=1,[99578]=1,[99579]=1,[39785]=1,[39786]=1,[39787]=1,[39788]=1,[39789]=1,[39790]=1,[39791]=1,[41232647]=1,[16960120]=1,[88453933]=1,[32600024]=1,[40398073]=1,[13171876]=1,[48658295]=1}\n";

    [TearDown]
    public void TearDown()
    {
        EraDuelEventAuditHarness.CleanupActors();
    }

    static Dictionary<string, List<Character_Trainable>> Scopes(
        Character_Trainable owner = null,
        Character_Trainable target = null,
        Character_Trainable source = null,
        Character_Trainable opponent = null)
    {
        var map = new Dictionary<string, List<Character_Trainable>>();
        if (owner != null) map["duelOwner"] = new List<Character_Trainable> { owner };
        if (target != null) map["duelTargets"] = new List<Character_Trainable> { target };
        if (source != null) map["duelSource"] = new List<Character_Trainable> { source };
        if (opponent != null) map["duelOpponent"] = new List<Character_Trainable> { opponent };
        return map;
    }

    static Func<Event.EventEntry.EventEntry_Question, EventInstance, int> ChooseOptionByKey(string optionKey)
    {
        return (q, ev) =>
        {
            for (int i = 0; i < q.options.Count; i++)
            {
                if (q.options[i].option == optionKey && EventUtility.CanSelectOption(ev, q.options[i]))
                    return i;
            }
            Assert.Fail($"Question '{q.label}' did not offer selectable option '{optionKey}'.");
            return -1;
        };
    }

    // =========================================================================
    // 1. EraArgostars Events (all 3: 59596_train, 79545_train, 79546_train)
    // =========================================================================

    [TestCase(59596, "ed_argostars_opt_0", false)]
    [TestCase(59596, "ed_argostars_opt_1", false)]
    [TestCase(59596, "ed_argostars_opt_2", false)]
    [TestCase(59596, "ed_argostars_opt_3", false)]
    [TestCase(59596, "ed_argostars_opt_10", false)]
    [TestCase(59596, "ed_argostars_opt_20", false)]
    [TestCase(59596, "ed_argostars_opt_21", true)]
    [TestCase(79545, "ed_argostars_opt_1", false)]
    [TestCase(79545, "ed_argostars_opt_2", false)]
    [TestCase(79545, "ed_argostars_opt_10", false)]
    [TestCase(79546, "ed_argostars_opt_1", false)]
    [TestCase(79546, "ed_argostars_opt_3", false)]
    [TestCase(79546, "ed_argostars_opt_20", false)]
    public void Argostars_TrainEvents_InteractiveMenuAndAPBranches(int cardId, string optionKey, bool allowStub)
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Coach", isMale: true);
        var athlete = EraDuelEventAuditHarness.CreateActor("Parthe", isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(
            cardId, "train", owner,
            Scopes(owner: owner, target: athlete, source: athlete),
            chooseQuestionOption: ChooseOptionByKey(optionKey));
        res.AssertSucceeded($"Argostars {cardId}:train ({optionKey})", allowKnownUnimplementedStub: allowStub);
        Assert.GreaterOrEqual(res.QuestionsAnswered, 1, $"Argostars {cardId}:train should present training menu");
    }

    [TestCase("ed_argostars_opt_2")]
    [TestCase("ed_argostars_opt_3")]
    public void Argostars_59596_FemaleOwnerUsesFingerFallback(string optionKey)
    {
        var owner = EraDuelEventAuditHarness.CreateActor("FemaleCoach", isMale: false);
        var athlete = EraDuelEventAuditHarness.CreateActor("Adra", isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(
            59596, "train", owner,
            Scopes(owner: owner, target: athlete, source: athlete),
            chooseQuestionOption: ChooseOptionByKey(optionKey));
        res.AssertSucceeded($"Argostars 59596:train female owner ({optionKey})");
        Assert.GreaterOrEqual(res.QuestionsAnswered, 1);
    }

    // =========================================================================
    // 2. EraDragonmaid Events (all 26 events)
    // =========================================================================

    [TestCase(39785)]
    [TestCase(39786)]
    [TestCase(39787)]
    [TestCase(39788)]
    [TestCase(39789)]
    [TestCase(39790)]
    [TestCase(39791)]
    public void Dragonmaid_All7Xyz_SummonSelf(int cardId)
    {
        var maid = EraDuelEventAuditHarness.CreateActor("Maid_" + cardId, isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(
            cardId, "summon_self", maid,
            Scopes(target: maid, source: maid));
        res.AssertSucceeded($"Dragonmaid {cardId}:summon_self");
    }

    [TestCase(39785)]
    [TestCase(39786)]
    [TestCase(39787)]
    [TestCase(39788)]
    [TestCase(39789)]
    [TestCase(39790)]
    [TestCase(39791)]
    public void Dragonmaid_All7Xyz_SummonOther_MaleOwner(int cardId)
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Master", isMale: true);
        var maid = EraDuelEventAuditHarness.CreateActor("StolenMaid_" + cardId, isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(
            cardId, "summon_other", owner,
            Scopes(owner: owner, target: maid, source: maid));
        res.AssertSucceeded($"Dragonmaid {cardId}:summon_other (male owner)");
    }

    [Test]
    public void Dragonmaid_39785_SummonOther_FemaleOwnerFallback()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Mistress", isMale: false);
        var maid = EraDuelEventAuditHarness.CreateActor("StolenMaid", isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(
            39785, "summon_other", owner,
            Scopes(owner: owner, target: maid, source: maid));
        res.AssertSucceeded("Dragonmaid 39785:summon_other (female owner fallback)");
    }

    [TestCase(39785)]
    [TestCase(39786)]
    [TestCase(39787)]
    [TestCase(39788)]
    [TestCase(39789)]
    [TestCase(39790)]
    [TestCase(39791)]
    public void Dragonmaid_All7Xyz_Feed(int cardId)
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Master", isMale: true);
        var maid = EraDuelEventAuditHarness.CreateActor("Maid_" + cardId, isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(
            cardId, "feed", owner,
            Scopes(owner: owner, target: maid, source: maid));
        res.AssertSucceeded($"Dragonmaid {cardId}:feed");
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Dragonmaid_39785_Recruit(bool maleOwner)
    {
        var owner = EraDuelEventAuditHarness.CreateActor(maleOwner ? "Master" : "Mistress", isMale: maleOwner);
        var maid = EraDuelEventAuditHarness.CreateActor("RecruitMaid", isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(
            39785, "recruit", owner,
            Scopes(owner: owner, target: maid, source: maid));
        res.AssertSucceeded($"Dragonmaid 39785:recruit (maleOwner={maleOwner})");
    }

    [Test]
    public void Dragonmaid_79690_Service()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Master", isMale: true);
        var maid = EraDuelEventAuditHarness.CreateActor("House", isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(
            79690, "service", owner,
            Scopes(owner: owner, target: maid, source: maid));
        res.AssertSucceeded("Dragonmaid 79690:service");
    }

    [TestCase("1")]
    [TestCase("2")]
    [TestCase("3")]
    [TestCase("4")]
    [TestCase("5")]
    public void Dragonmaid_79691_Reward_AllCounterTiers(string counters)
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Master", isMale: true);
        var maid = EraDuelEventAuditHarness.CreateActor("House", isMale: false);
        var extra = new Dictionary<string, List<string>> { ["duelCounters"] = new List<string> { counters } };
        var res = EraDuelEventAuditHarness.RunDuelEvent(
            79691, "reward", owner,
            Scopes(owner: owner, target: maid, source: maid),
            extraAppend: extra);
        res.AssertSucceeded($"Dragonmaid 79691:reward (counters={counters})");
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Dragonmaid_99690_Punish(bool maleOwner)
    {
        var owner = EraDuelEventAuditHarness.CreateActor(maleOwner ? "Master" : "Mistress", isMale: maleOwner);
        var maid = EraDuelEventAuditHarness.CreateActor("House", isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(
            99690, "punish", owner,
            Scopes(owner: owner, target: maid, source: maid));
        res.AssertSucceeded($"Dragonmaid 99690:punish (maleOwner={maleOwner})");
    }

    [Test]
    public void Dragonmaid_99691_Greeting()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Master", isMale: true);
        var maid = EraDuelEventAuditHarness.CreateActor("Kitchen", isMale: false);
        var res = EraDuelEventAuditHarness.RunDuelEvent(
            99691, "greeting", owner,
            Scopes(owner: owner, target: maid, source: maid));
        res.AssertSucceeded("Dragonmaid 99691:greeting");
    }

    // =========================================================================
    // 3. Lua Trigger Scenarios (Argostars + Dragonmaid)
    // =========================================================================

    [Test]
    public void Lua_Argostars_59596_79545_79546_EmitTrain()
    {
        // 59596: SS 99578 from S/T Zone while 59596 is in GY -> triggers 59596 ② -> sets 99579 -> duel:59596:train
        string lua59596 = GenderHeader + @"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(99578,0,0,LOCATION_SZONE,0,POS_FACEUP)
Debug.AddCard(59596,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(99579,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        bool activated99578 = false;
        var (_, hits59596) = EraDuelEventAuditHarness.RunLuaScenario(lua59596, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!activated99578)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 99578);
                    if (idx >= 0) { activated99578 = true; return p.Activate(idx); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int idx = EraDuelEventAuditHarness.FindAct(p, 59596);
                return idx >= 0 ? p.Chain(idx) : p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits59596, "duel:59596:train", out var h59596),
            "59596 ② must emit duel:59596:train");
        Assert.AreEqual(99579, h59596.FirstTarget);

        // 79545: 9 Voltage Counters on Field, activate 79546 -> 10th counter -> e4 triggers -> sets 99578 -> duel:79545:train
        string lua79545 = GenderHeader + @"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local fs=Debug.AddCard(79545,0,0,LOCATION_SZONE,5,POS_FACEUP)
Debug.PreAddCounter(fs,COUNTER_VOLTAGE,9)
Debug.AddCard(79546,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(99578,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        bool activated79546 = false;
        var (_, hits79545) = EraDuelEventAuditHarness.RunLuaScenario(lua79545, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!activated79546)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 79546);
                    if (idx >= 0) { activated79546 = true; return p.Activate(idx); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.YesNo) return p.No(); // decline 79546 optional banish
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int idx = EraDuelEventAuditHarness.FindAct(p, 79545);
                return idx >= 0 ? p.Chain(idx) : p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits79545, "duel:79545:train", out var h79545),
            "79545 ④ must emit duel:79545:train");
        Assert.AreEqual(99578, h79545.FirstTarget);

        // 79546: face-up in S/T Zone + 99578 in GY -> activate 79546 ③ -> sets 99578 -> duel:79546:train
        string lua79546 = GenderHeader + @"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(79546,0,0,LOCATION_SZONE,0,POS_FACEUP)
Debug.AddCard(99578,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.ReloadFieldEnd()
";
        bool activated79546Eff = false;
        var (_, hits79546) = EraDuelEventAuditHarness.RunLuaScenario(lua79546, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!activated79546Eff)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 79546);
                    if (idx >= 0) { activated79546Eff = true; return p.Activate(idx); }
                }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits79546, "duel:79546:train", out var h79546),
            "79546 ③ must emit duel:79546:train");
        Assert.AreEqual(99578, h79546.FirstTarget);
    }

    [Test]
    public void Lua_Dragonmaid_39785_SummonSelf_SummonOther_Feed_Recruit()
    {
        // summon_self: overlay own House Dragonmaid (41232647) into 39785
        string luaSelf = GenderHeader + @"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(41232647,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39785,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        bool done = false;
        var (_, hitsSelf) = EraDuelEventAuditHarness.RunLuaScenario(luaSelf, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!done)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 39785);
                    if (idx >= 0) { done = true; return p.Activate(idx); }
                }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsSelf, "duel:39785:summon_self", out _),
            "39785 overlay own House must emit duel:39785:summon_self");

        // summon_other: overlay opponent's LIGHT Dragon (89631139) into 39785
        string luaOther = GenderHeader + @"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(89631139,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39785,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        done = false;
        var (_, hitsOther) = EraDuelEventAuditHarness.RunLuaScenario(luaOther, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!done)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 39785);
                    if (idx >= 0) { done = true; return p.Activate(idx); }
                }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsOther, "duel:39785:summon_other", out _),
            "39785 overlay opponent Dragon must emit duel:39785:summon_other");

        // feed + recruit: P0 alt-Xyz summons 39785 onto 41232647 with 79690 face-up (adds +1 mat in End Phase -> 2 mats),
        // then on P1's turn P1 Normal Summons Kitchen Dragonmaid (16960120) and P0 chains 39785 ② -> emits feed + recruit
        string luaFeedRecruit = GenderHeader + @"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(79690,0,0,LOCATION_SZONE,0,POS_FACEUP)
Debug.AddCard(41232647,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39785,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(16960120,1,1,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(42055234,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(16960120,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        bool madeHouse = false, p0Ended = false, p1Summoned = false;
        var (_, hitsFR) = EraDuelEventAuditHarness.RunLuaScenario(luaFeedRecruit, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (p.Player == 0)
                {
                    if (!madeHouse)
                    {
                        int idx = EraDuelEventAuditHarness.FindAct(p, 39785);
                        if (idx >= 0) { madeHouse = true; return p.Activate(idx); }
                    }
                    if (!p0Ended && p.CanEndPhase) { p0Ended = true; return p.EndPhase(); }
                    return null;
                }
                if (!p1Summoned && p.Summonable.Count > 0)
                {
                    p1Summoned = true;
                    return p.Summon(0);
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int idx = EraDuelEventAuditHarness.FindAct(p, 39785);
                if (idx >= 0) return p.Chain(idx);
                return p.Activatable.Count > 0 ? p.Chain(0) : p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsFR, "duel:39785:feed", out _),
            "39785 ② must emit duel:39785:feed");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsFR, "duel:39785:recruit", out var hRec),
            "39785 ② destroying Female with 2+ mats must emit duel:39785:recruit");
        Assert.AreEqual(16960120, hRec.FirstTarget);
    }

    [TestCase(39786u, 16960120u, true)]  // Kitchen: Battle Phase feed
    [TestCase(39787u, 88453933u, false)] // Parlor: Main Phase feed (negate opp face-up monster)
    [TestCase(39788u, 32600024u, false)] // Chamber: Main Phase feed (banish Hospitality in GY)
    [TestCase(39789u, 40398073u, false)] // Nurse: Main Phase feed (SS Lv4- Dragon from Deck)
    [TestCase(39790u, 13171876u, false)] // Laundry: Main Phase feed (shuffle opp card into Deck)
    public void Lua_Dragonmaid_39786_To_39790_SummonSelfAndFeed(uint xyzId, uint ownMatId, bool battlePhase)
    {
        string lua = GenderHeader + $@"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard({ownMatId},0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard({xyzId},0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(78231355,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(16960120,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(16960120,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(16960120,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        bool summoned = false;
        bool fed = false;
        bool enteredBp = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!summoned)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, xyzId);
                    if (idx >= 0) { summoned = true; return p.Activate(idx); }
                }
                if (!battlePhase && !fed)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, xyzId);
                    if (idx >= 0) { fed = true; return p.Activate(idx); }
                }
                if (battlePhase && !enteredBp && p.CanBattlePhase)
                {
                    enteredBp = true;
                    return p.BattlePhase();
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!fed)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, xyzId);
                    if (idx >= 0) { fed = true; return p.Activate(idx); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                // Decline on-summon trigger so feed runs cleanly
                return p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, $"duel:{xyzId}:summon_self", out _),
            $"{xyzId} must emit duel:{xyzId}:summon_self");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, $"duel:{xyzId}:feed", out _),
            $"{xyzId} ② must emit duel:{xyzId}:feed");
    }

    [Test]
    public void Lua_Dragonmaid_39791_SummonSelfAndStandbyFeed()
    {
        // summon_self + next Standby Phase feed on 39791 (Lady's)
        string lua = GenderHeader + @"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(48658295,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39791,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(16960120,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(16960120,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(16960120,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        bool summoned = false;
        bool endedTurn = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!summoned)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 39791);
                    if (idx >= 0) { summoned = true; return p.Activate(idx); }
                }
                if (!endedTurn && p.CanEndPhase)
                {
                    endedTurn = true;
                    return p.EndPhase();
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int idx = EraDuelEventAuditHarness.FindAct(p, 39791);
                return idx >= 0 ? p.Chain(idx) : p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39791:summon_self", out _),
            "39791 must emit duel:39791:summon_self");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39791:feed", out _),
            "39791 ② Standby Phase must emit duel:39791:feed");
    }

    [Test]
    public void Lua_Dragonmaid_SpellsAndTraps_EmitServiceRewardPunishGreeting()
    {
        // 79690 (service) + 79691 (reward) + 99690 (punish) in End Phase
        string luaEndPhase = GenderHeader + @"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(79690,0,0,LOCATION_SZONE,0,POS_FACEUP)
Debug.AddCard(79691,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(99690,0,0,LOCATION_SZONE,1,POS_FACEUP)
Debug.AddCard(41232647,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39785,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(39786,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(16960120,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(16960120,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        bool madeHouseEp = false, ended = false;
        var (_, hitsEp) = EraDuelEventAuditHarness.RunLuaScenario(luaEndPhase, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!madeHouseEp)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 39785);
                    if (idx >= 0) { madeHouseEp = true; return p.Activate(idx); }
                }
                if (!ended && p.CanEndPhase) { ended = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                foreach (uint code in new uint[] { 79690, 79691, 99690 })
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, code);
                    if (idx >= 0) return p.Chain(idx);
                }
                return p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsEp, "duel:79690:service", out _),
            "79690 ② End Phase must emit duel:79690:service");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsEp, "duel:79691:reward", out var hRew),
            "79691 ① End Phase must emit duel:79691:reward");
        Assert.GreaterOrEqual(hRew.Counters, 1);
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsEp, "duel:99690:punish", out var hPun),
            "99690 ① End Phase must emit duel:99690:punish");
        Assert.AreEqual(1, hPun.Counters);

        // 99691 (greeting) in Standby Phase from hand with empty field
        string luaGreeting = GenderHeader + @"
Debug.SetAIName('Audit')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(99691,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(16960120,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39786,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(16960120,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        bool activatedGreeting = false;
        var (_, hitsGr) = EraDuelEventAuditHarness.RunLuaScenario(luaGreeting, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                if (!activatedGreeting)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 99691);
                    if (idx >= 0) { activatedGreeting = true; return p.Chain(idx); }
                }
                return p.Pass();
            }
            if (p.Kind == OcgPromptKind.IdleCommand) return null;
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsGr, "duel:99691:greeting", out var hGr),
            "99691 ① Standby Phase must emit duel:99691:greeting");
        Assert.AreEqual(39786, hGr.FirstTarget);
    }
}
