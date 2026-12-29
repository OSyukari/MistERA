using System;
using System.Collections.Generic;
using MistEra.Duels.Ocg;
using NUnit.Framework;

/// <summary>
/// Comprehensive EditMode audit tests for EraGoblin (30 events), EraOrc (9 events), and EraHarpie (4 events).
/// Verifies both real Event/COM execution (zero AP failures) and Lua Stage.Notify emission + polarity.
/// </summary>
public class EraAudit_GoblinOrcHarpieChecks
{
    const string GoblinGender = "EraGenderTable={[39650]=2,[39651]=2,[39652]=2,[39653]=2,[59650]=2,[59651]=2,[59652]=1,[59655]=1,[66676]=1,[14558127]=1,[72270339]=1,[46986414]=2}\n";
    const string OrcGender = "EraGenderTable={[39920]=2,[39921]=2,[39922]=2,[39923]=2,[14558127]=1,[72270339]=1}\n";
    const string HarpieGender = "EraGenderTable={[39730]=2,[39731]=1,[39732]=2,[39733]=1,[39734]=1,[39735]=1,[59732]=1,[59733]=1}\n";

    [TearDown]
    public void TearDown()
    {
        EraDuelEventAuditHarness.CleanupActors();
    }

    static Dictionary<string, List<Character_Trainable>> PairScopes(
        Character_Trainable owner, Character_Trainable opponent, Character_Trainable source, Character_Trainable target)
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

    // -------------------------------------------------------------------------
    // 1. EraGoblin: all 30 events (real Event + COM execution)
    // -------------------------------------------------------------------------

    [Test]
    public void EraGoblin_All30Events_ExecuteCleanly()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("GoblinOwner", isMale: true);
        var oppFemale = EraDuelEventAuditHarness.CreateActor("OppDuelist", isMale: false);
        var goblin = EraDuelEventAuditHarness.CreateActor("GoblinMale", isMale: true);
        var female = EraDuelEventAuditHarness.CreateActor("CaptiveFemale", isMale: false);

        var paired = PairScopes(owner, oppFemale, goblin, female);
        var solo = PairScopes(owner, oppFemale, null, female);

        var cases = new (int card, string trig, Dictionary<string, List<Character_Trainable>> scopes, Dictionary<string, List<string>> extra)[]
        {
            (39650, "weaken", paired, null),
            (39650, "regroup", paired, Extra(("duelCounters", "2"))),
            (39651, "capture", paired, null),
            (39651, "heal", paired, Extra(("duelCounters", "2"))),
            (39651, "heal_master", paired, Extra(("duelCounters", "300"), ("skipOpening", "1"))),
            (39652, "train", solo, null),
            (39652, "reaction", solo, null),
            (39652, "transform", paired, null),
            (39653, "stop", solo, Extra(("duelCounters", "0"))),
            (59650, "summon", solo, null),
            (59650, "equip", paired, null),
            (59650, "attack", paired, null),
            (59650, "stench", solo, null),
            (59651, "equip", paired, null),
            (59652, "summon", paired, null),
            (59652, "birth", solo, null),
            (59652, "attach", paired, null),
            (59652, "boost", paired, null),
            (59655, "summon", solo, null),
            (59655, "attach", solo, null),
            (59655, "reaction", solo, null),
            (66676, "summon", solo, null),
            (66676, "levelTwo", solo, null),
            (66676, "synchro", solo, null),
            (79651, "den", paired, Extra(("duelCounters", "1000"))),
            (79652, "crown", paired, null),
            (79653, "rope", solo, null),
            (79653, "shield", solo, null),
            (79653, "recover", solo, null),
            (79653, "reaction", solo, null),
        };

        Assert.AreEqual(30, cases.Length, "Expected all 30 EraGoblin events");
        foreach (var (card, trig, scopes, extra) in cases)
        {
            var res = EraDuelEventAuditHarness.RunDuelEvent(card, trig, owner, scopes, extra);
            res.AssertSucceeded($"EraGoblin {card}:{trig}");
        }

        // Also exercise 39653:stop with duelCounters=1 (already no panties branch)
        var stop1 = EraDuelEventAuditHarness.RunDuelEvent(39653, "stop", owner, solo, Extra(("duelCounters", "1")));
        stop1.AssertSucceeded("EraGoblin 39653:stop (counters=1)");
    }

    // -------------------------------------------------------------------------
    // 2. EraOrc: all 9 events (real Event + COM execution)
    // -------------------------------------------------------------------------

    [Test]
    public void EraOrc_All9Events_ExecuteCleanly()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("OrcOwner", isMale: true);
        var oppFemale = EraDuelEventAuditHarness.CreateActor("OppDuelist", isMale: false);
        var orc = EraDuelEventAuditHarness.CreateActor("OrcMale", isMale: true);
        var female = EraDuelEventAuditHarness.CreateActor("OrcCaptive", isMale: false);

        var paired = PairScopes(owner, oppFemale, orc, female);
        var solo = PairScopes(owner, oppFemale, null, female);

        var cases = new (int card, string trig, Dictionary<string, List<Character_Trainable>> scopes)[]
        {
            (39920, "destroy", paired),
            (39920, "battle", paired),
            (39921, "battle", paired),
            (39922, "battle", paired),
            (39923, "battle", paired),
            (39923, "revive", solo),
            (39923, "equip", paired),
            (79896, "capture", solo),
            (79896, "endPhase", solo),
        };

        Assert.AreEqual(9, cases.Length, "Expected all 9 EraOrc events");
        foreach (var (card, trig, scopes) in cases)
        {
            var res = EraDuelEventAuditHarness.RunDuelEvent(card, trig, owner, scopes);
            res.AssertSucceeded($"EraOrc {card}:{trig}");
        }
    }

    // -------------------------------------------------------------------------
    // 3. EraHarpie: all 4 events (real Event + COM execution)
    // -------------------------------------------------------------------------

    [Test]
    public void EraHarpie_All4Events_ExecuteCleanly()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("HarpieOwner", isMale: true);
        var oppFemale = EraDuelEventAuditHarness.CreateActor("OppDuelist", isMale: false);
        var dragon = EraDuelEventAuditHarness.CreateActor("MasterDragon", isMale: true);
        var harpie = EraDuelEventAuditHarness.CreateActor("HarpieGirl", isMale: false);

        var paired = PairScopes(owner, oppFemale, dragon, harpie);
        var solo = PairScopes(owner, oppFemale, null, harpie);

        var cases = new (int card, string trig, Dictionary<string, List<Character_Trainable>> scopes)[]
        {
            (39730, "breed", solo),
            (39730, "serve", paired),
            (39735, "reaction", paired),
            (79730, "nest", paired),
        };

        Assert.AreEqual(4, cases.Length, "Expected all 4 EraHarpie events");
        foreach (var (card, trig, scopes) in cases)
        {
            var res = EraDuelEventAuditHarness.RunDuelEvent(card, trig, owner, scopes);
            res.AssertSucceeded($"EraHarpie {card}:{trig}");
        }
    }

    // -------------------------------------------------------------------------
    // 4. EraHarpie Lua trigger scenarios (all 4 triggers)
    // -------------------------------------------------------------------------

    [Test]
    public void Lua_EraHarpie_All4Triggers()
    {
        // 39730:breed (female Harpie 39731 activates -> 39730 chains on EVENT_CHAIN_SOLVED) + 39730:serve (Main Phase SS)
        // + 39735:reaction + 79730:nest (End Phase with Field Spell 79730 at LOCATION_SZONE seq 5)
        string lua = HarpieGender + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39730,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39731,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(39733,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(39735,0,0,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
Debug.AddCard(79730,0,0,LOCATION_SZONE,5,POS_FACEUP)
Debug.AddCard(39734,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39732,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39730,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool actBaby = false, actServe = false, ended = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!actBaby)
                {
                    int i = EraDuelEventAuditHarness.FindAct(p, 39731);
                    if (i >= 0) { actBaby = true; return p.Activate(i); }
                }
                if (!actServe)
                {
                    int i = EraDuelEventAuditHarness.FindAct(p, 39730);
                    if (i >= 0) { actServe = true; return p.Activate(i); }
                }
                if (!ended) { ended = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int i = EraDuelEventAuditHarness.FindAct(p, 39730);
                if (i >= 0) return p.Chain(i);
                int forced = p.Activatable.FindIndex(a => a.Forced || a.DescKind != 0);
                return forced >= 0 ? p.Chain(forced) : p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39730:breed", out _), "39730:breed fired");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39730:serve", out _), "39730:serve fired");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39735:reaction", out _), "39735:reaction fired");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79730:nest", out _), "79730:nest fired");
    }

    // -------------------------------------------------------------------------
    // 5. EraOrc Lua trigger scenarios (all 9 triggers)
    // -------------------------------------------------------------------------

    [Test]
    public void Lua_EraOrc_DestroyAndCaptureAndEndPhase()
    {
        // 39920:destroy destroys opp female -> 79896:capture places as Seedbag -> End Phase 79896:endPhase
        string lua = OrcGender + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39920,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(79896,0,0,LOCATION_SZONE,0,POS_FACEUP)
Debug.AddCard(14558127,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39920,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool destroyed = false, ended = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!destroyed)
                {
                    int i = EraDuelEventAuditHarness.FindAct(p, 39920);
                    if (i >= 0) { destroyed = true; return p.Activate(i); }
                }
                if (!ended) { ended = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectCard)
            {
                // Pick opponent's female monster (14558127)
                for (int i = 0; i < p.Cards.Count; i++)
                    if (p.Cards[i].Card.Code == 14558127) return p.Select(new[] { i });
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int i = EraDuelEventAuditHarness.FindAct(p, 79896);
                return i >= 0 ? p.Chain(i) : p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39920:destroy", out _), "39920:destroy fired");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79896:capture", out _), "79896:capture fired");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79896:endPhase", out _), "79896:endPhase fired");
    }

    [Test]
    public void Lua_EraOrc_All4BattleTriggers()
    {
        // All 4 Orcs (39920, 39921, 39922, 39923) destroy an opponent female by battle
        foreach (int orcId in new[] { 39920, 39921, 39922, 39923 })
        {
            string lua = OrcGender + $@"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard({orcId},0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(14558127,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39920,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
            bool bp = false, attacked = false;
            var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
            {
                if (p.Kind == OcgPromptKind.IdleCommand)
                {
                    if (!bp) { bp = true; return p.BattlePhase(); }
                    return null;
                }
                if (p.Kind == OcgPromptKind.BattleCommand)
                {
                    if (!attacked && p.Attackers.Count > 0) { attacked = true; return p.Attack(0); }
                    return null;
                }
                if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
                return EraDuelEventAuditHarness.DefaultSelect(p);
            });

            Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, $"duel:{orcId}:battle", out var h)
                && h.Doer == orcId && h.FirstTarget == 14558127, $"{orcId}:battle fired");
        }
    }

    [Test]
    public void Lua_EraOrc_39923_ReviveAndEquip()
    {
        // 39923:revive from Extra Deck while controlling Orc Tuner 39920; 39923:equip destroys & equips opp female while aroused
        string lua = OrcGender + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local t=Debug.AddCard(39920,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
local et=Effect.CreateEffect(t)
et:SetType(EFFECT_TYPE_SINGLE)
et:SetCode(EFFECT_ADD_TYPE)
et:SetValue(TYPE_TUNER)
t:RegisterEffect(et)
Debug.AddCard(39923,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(39923,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(14558127,1,1,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(72270339,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39920,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool revived = false, equipped = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!revived)
                {
                    for (int i = 0; i < p.Activatable.Count; i++)
                    {
                        if (p.Activatable[i].Card.Code == 39923 && p.Activatable[i].Card.Location == OcgLocation.Extra)
                        {
                            revived = true;
                            return p.Activate(i);
                        }
                    }
                }
                if (!equipped)
                {
                    for (int i = 0; i < p.Activatable.Count; i++)
                    {
                        if (p.Activatable[i].Card.Code == 39923 && p.Activatable[i].Card.Location == OcgLocation.MZone)
                        {
                            equipped = true;
                            return p.Activate(i);
                        }
                    }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39923:revive", out _), "39923:revive fired");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39923:equip", out _), "39923:equip fired");
    }

    // -------------------------------------------------------------------------
    // 6. EraGoblin Lua trigger scenarios + regression tests for polarity fixes
    // -------------------------------------------------------------------------

    [Test]
    public void Lua_EraGoblin_39650_WeakenAndRegroup()
    {
        // 39650 Tributed for Level 6 Tribute Summon -> SS 39651 & weaken opp female (39650:weaken);
        // then attacker destroys opp female by battle -> 39650 regroups from GY (39650:regroup)
        string luaWeaken = GoblinGender + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39650,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(6637331,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(39651,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(14558127,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39650,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool tributed = false, bp = false, attacked = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(luaWeaken, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.EffectYesNo && p.Card.Code == 39651)
                return p.No(); // keep 39650 in GY so it can trigger regroup on battle destruction
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int i = EraDuelEventAuditHarness.FindAct(p, 39650);
                return i >= 0 ? p.Chain(i) : p.Pass();
            }
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!tributed && p.Summonable.Count > 0) { tributed = true; return p.Summon(0); }
                if (!bp) { bp = true; return p.BattlePhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!attacked && p.Attackers.Count > 0) { attacked = true; return p.Attack(0); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39650:weaken", out _), "39650:weaken fired");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39650:regroup", out _), "39650:regroup fired");
    }

    [Test]
    public void Lua_EraGoblin_39651_CaptureHealAndMaster()
    {
        string lua = GoblinGender + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39651,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(14558127,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39650,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39650,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool ended = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!ended) { ended = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int i = EraDuelEventAuditHarness.FindAct(p, 39651);
                return i >= 0 ? p.Chain(i) : p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39651:capture", out _), "39651:capture fired");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39651:heal", out _), "39651:heal fired");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39651:heal_master", out _), "39651:heal_master fired");
    }

    [Test]
    public void Lua_EraGoblin_39652_TrainTransformReaction_And_39653_Stop()
    {
        // 39652: train + reaction (End Phase) + transform; 39653: stop
        string lua = GoblinGender + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39652,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39653,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(39650,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(14558127,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(66676,1,1,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(39650,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool trained = false, bp = false, attacked = false, ended = false, transformed = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!trained) { int i = EraDuelEventAuditHarness.FindAct(p, 39652); if (i >= 0) { trained = true; return p.Activate(i); } }
                if (!bp) { bp = true; return p.BattlePhase(); }
                if (!transformed) { int i = EraDuelEventAuditHarness.FindAct(p, 39652); if (i >= 0) { transformed = true; return p.Activate(i); } }
                if (!ended) { ended = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!attacked)
                {
                    for (int i = 0; i < p.Attackers.Count; i++)
                        if (p.Attackers[i].Card.Code == 39653) { attacked = true; return p.Attack(i); }
                }
                return p.Main2();
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int i = EraDuelEventAuditHarness.FindAct(p, 39653);
                return i >= 0 ? p.Chain(i) : p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39652:train", out _), "39652:train fired");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39652:transform", out _), "39652:transform fired");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39653:stop", out _), "39653:stop fired");

        // 39652:reaction in End Phase while still on field with a controlled female
        string luaReact = GoblinGender + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39652,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(14558127,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(39650,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool endReact = false;
        var (_, hitsReact) = EraDuelEventAuditHarness.RunLuaScenario(luaReact, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand && !endReact) { endReact = true; return p.EndPhase(); }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsReact, "duel:39652:reaction", out _), "39652:reaction fired");
    }

    [Test]
    public void Lua_EraGoblin_59650_PolarityGuardOnMaleTarget()
    {
        // Regression test for c59650.lua fix: attacking a Male DEF monster inflicts battle damage
        // but MUST NOT emit duel:59650:attack (com_sex_P_doggy requires female receiver).
        string lua = GoblinGender + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(59650,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(46986414,1,1,LOCATION_MZONE,0,POS_FACEUP_DEFENSE) -- Male DEF target
Debug.AddCard(39650,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool bp = false, attacked = false;
        var (board, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!bp) { bp = true; return p.BattlePhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!attacked && p.Attackers.Count > 0) { attacked = true; return p.Attack(0); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.Less(board.Players[1].LP, 8000, "59650 still inflicts battle damage vs Male DEF");
        Assert.IsFalse(EraDuelEventAuditHarness.HasHit(hits, "duel:59650:attack", out _), "59650:attack must NOT fire on Male target");
    }

    [Test]
    public void Lua_EraGoblin_59650_59651_59652_59655_66676_79651_79652_79653_Triggers()
    {
        // 79651:den (Field Spell at LOCATION_SZONE, seq 5)
        string luaDen = GoblinGender + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(79651,0,0,LOCATION_SZONE,5,POS_FACEUP)
Debug.AddCard(39650,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39650,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool bpDen = false, atkDen = false;
        var (_, hitsDen) = EraDuelEventAuditHarness.RunLuaScenario(luaDen, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand && !bpDen) { bpDen = true; return p.BattlePhase(); }
            if (p.Kind == OcgPromptKind.BattleCommand && !atkDen && p.Attackers.Count > 0) { atkDen = true; return p.Attack(0); }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return null;
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsDen, "duel:79651:den", out _), "79651:den fired");

        // 79652:crown regression: without any Male Goblin, must NOT emit invalid-polarity duel:79652:crown
        string luaCrownNoGoblin = GoblinGender + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(79652,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(59652,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(14558127,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39650,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool actCrown = false;
        var (_, hitsCrownNoGob) = EraDuelEventAuditHarness.RunLuaScenario(luaCrownNoGoblin, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand && !actCrown)
            {
                int i = EraDuelEventAuditHarness.FindAct(p, 79652);
                if (i >= 0) { actCrown = true; return p.Activate(i); }
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsFalse(EraDuelEventAuditHarness.HasHit(hitsCrownNoGob, "duel:79652:crown", out _),
            "79652:crown must NOT fire without a Male Goblin doer");

        // 59652:summon, birth, attach, boost
        string luaPrincess = GoblinGender + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39650,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39651,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(59652,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(39652,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(14558127,1,1,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(46986414,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK) -- opp Male
Debug.AddCard(39650,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool pSummon = false, pBirth = false, pBp = false, pEnd = false;
        var (_, hitsPr) = EraDuelEventAuditHarness.RunLuaScenario(luaPrincess, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!pSummon) { int i = EraDuelEventAuditHarness.FindAct(p, 59652); if (i >= 0) { pSummon = true; return p.Activate(i); } }
                if (!pBirth) { int i = EraDuelEventAuditHarness.FindAct(p, 59652); if (i >= 0) { pBirth = true; return p.Activate(i); } }
                if (!pBp) { pBp = true; return p.BattlePhase(); }
                if (!pEnd) { pEnd = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand) return p.EndPhase();
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int i = EraDuelEventAuditHarness.FindAct(p, 59652);
                return i >= 0 ? p.Chain(i) : p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsPr, "duel:59652:summon", out _), "59652:summon fired");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsPr, "duel:59652:birth", out _), "59652:birth fired");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsPr, "duel:59652:attach", out _), "59652:attach fired");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsPr, "duel:59652:boost", out _), "59652:boost fired");

        // 79652:crown positive case (with Male Goblin 39650 on field)
        string luaCrownOk = GoblinGender + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39650,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(79652,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(59652,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(14558127,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39650,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool actCrownOk = false;
        var (_, hitsCrownOk) = EraDuelEventAuditHarness.RunLuaScenario(luaCrownOk, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand && !actCrownOk)
            {
                int i = EraDuelEventAuditHarness.FindAct(p, 79652);
                if (i >= 0) { actCrownOk = true; return p.Activate(i); }
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsCrownOk, "duel:79652:crown", out var crOk)
            && crOk.Doer == 39650 && crOk.FirstTarget == 14558127, "79652:crown fired with Male Goblin doer");
    }

    [Test]
    public void Lua_EraGoblin_59650_59651_59655_66676_79653_RemainingTriggers()
    {
        // 59650:summon, attack, equip, stench
        string lua59650 = GoblinGender + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39650,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(59650,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(14558127,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(72270339,1,1,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(14558127,1,1,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
Debug.AddCard(39650,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool bp50 = false, sum50 = false, atk50 = false, end50 = false;
        var (_, hits50) = EraDuelEventAuditHarness.RunLuaScenario(lua59650, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!bp50) { bp50 = true; return p.BattlePhase(); }
                if (!end50) { end50 = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!sum50) { int i = EraDuelEventAuditHarness.FindAct(p, 59650); if (i >= 0) { sum50 = true; return p.Activate(i); } }
                if (!atk50 && p.Attackers.Count > 0) { atk50 = true; return p.Attack(0); }
                return p.Main2();
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int i = EraDuelEventAuditHarness.FindAct(p, 59650);
                return i >= 0 ? p.Chain(i) : p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits50, "duel:59650:summon", out _), "59650:summon fired");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits50, "duel:59650:attack", out _), "59650:attack fired");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits50, "duel:59650:equip", out _), "59650:equip fired");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits50, "duel:59650:stench", out _), "59650:stench fired");

        // 59651:equip
        string lua59651 = GoblinGender + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(59651,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(14558127,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39650,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool end51 = false;
        var (_, hits51) = EraDuelEventAuditHarness.RunLuaScenario(lua59651, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand && !end51) { end51 = true; return p.EndPhase(); }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int i = EraDuelEventAuditHarness.FindAct(p, 59651);
                return i >= 0 ? p.Chain(i) : p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits51, "duel:59651:equip", out _), "59651:equip fired");

        // 59655:summon, attach, reaction
        string lua59655 = GoblinGender + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39650,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(59655,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(79653,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(72270339,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39650,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool sum55 = false, end55 = false;
        var (_, hits55) = EraDuelEventAuditHarness.RunLuaScenario(lua59655, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!sum55) { int i = EraDuelEventAuditHarness.FindAct(p, 59655); if (i >= 0) { sum55 = true; return p.Activate(i); } }
                if (!end55) { end55 = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int i = EraDuelEventAuditHarness.FindAct(p, 59655);
                return i >= 0 ? p.Chain(i) : p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits55, "duel:59655:summon", out _), "59655:summon fired");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits55, "duel:59655:attach", out _), "59655:attach fired");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits55, "duel:59655:reaction", out _), "59655:reaction fired");

        // 66676:summon, levelTwo, synchro
        string lua66676 = GoblinGender + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(66676,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(39650,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(72270339,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(79653,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(73580471,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
local t=Debug.AddCard(39650,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
local et=Effect.CreateEffect(t)
et:SetType(EFFECT_TYPE_SINGLE)
et:SetCode(EFFECT_ADD_TYPE)
et:SetValue(TYPE_TUNER)
t:RegisterEffect(et)
local el=Effect.CreateEffect(t)
el:SetType(EFFECT_TYPE_SINGLE)
el:SetCode(EFFECT_CHANGE_LEVEL)
el:SetValue(4)
t:RegisterEffect(el)
Debug.AddCard(39650,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool ns66 = false, syn66 = false, lv266 = false;
        var (_, hits66) = EraDuelEventAuditHarness.RunLuaScenario(lua66676, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!ns66) { ns66 = true; return p.Summon(0); }
                if (!syn66) { int i = EraDuelEventAuditHarness.FindSpSummon(p, 73580471); if (i >= 0) { syn66 = true; return p.SpSummon(i); } }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int i = EraDuelEventAuditHarness.FindAct(p, 66676);
                return i >= 0 ? p.Chain(i) : p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits66, "duel:66676:summon", out _), "66676:summon fired");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits66, "duel:66676:synchro", out _), "66676:synchro fired");

        string lua66676Lv2 = GoblinGender + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(66676,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(72270339,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39650,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        var (_, hits66Lv2) = EraDuelEventAuditHarness.RunLuaScenario(lua66676Lv2, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand && !lv266)
            {
                int i = EraDuelEventAuditHarness.FindAct(p, 66676);
                if (i >= 0) { lv266 = true; return p.Activate(i); }
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits66Lv2, "duel:66676:levelTwo", out _), "66676:levelTwo fired");

        // 79653:rope, shield, recover, reaction
        string lua79653 = GoblinGender + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(79653,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(79653,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(53129443,0,0,LOCATION_HAND,0,POS_FACEDOWN) -- Dark Hole
local pr=Debug.AddCard(59652,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39650,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39651,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39650,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
local e=Effect.GlobalEffect()
e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
e:SetCode(EVENT_ADJUST)
e:SetOperation(function(ev) ev:Reset() Era.AddXyzMaterial(pr,0,2) end)
Duel.RegisterEffect(e,0)";
        bool eq53 = false, hole53 = false, rec53 = false, end53 = false;
        var (_, hits53) = EraDuelEventAuditHarness.RunLuaScenario(lua79653, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!eq53)
                {
                    for (int i = 0; i < p.Activatable.Count; i++)
                        if (p.Activatable[i].Card.Code == 79653 && p.Activatable[i].Card.Location == OcgLocation.Hand)
                        { eq53 = true; return p.Activate(i); }
                }
                if (!hole53) { int i = EraDuelEventAuditHarness.FindAct(p, 53129443); if (i >= 0) { hole53 = true; return p.Activate(i); } }
                if (!rec53)
                {
                    for (int i = 0; i < p.Activatable.Count; i++)
                        if (p.Activatable[i].Card.Code == 79653 && p.Activatable[i].Card.Location == OcgLocation.Grave)
                        { rec53 = true; return p.Activate(i); }
                }
                if (!end53) { end53 = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits53, "duel:79653:rope", out _), "79653:rope fired");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits53, "duel:79653:shield", out _), "79653:shield fired");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits53, "duel:79653:recover", out _), "79653:recover fired");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits53, "duel:79653:reaction", out _), "79653:reaction fired");
    }
}
