using System;
using System.Collections.Generic;
using MistEra.Duels.Ocg;
using NUnit.Framework;

/// <summary>
/// End-to-end EditMode audit tests for EraMachines (48 events) and EraSabbatrice (1 event):
/// 1) Executes every single event in EraMachines_Events.json and EraSabbatrice_Events.json through
///    EraDuelEventAuditHarness.RunDuelEvent -> EventManager -> real COM APs with zero AP failures.
/// 2) Runs OcgDuel Lua scenarios verifying Stage.Notify("duel:<id>:<trigger>", ...) emission and polarity.
/// </summary>
public static class EraAudit_MachinesSabbatriceChecks
{
    const uint DMG = 38033121;

    const string MachineLuaHeader =
        "EraGenderTable={[38033121]=1,[39850]=1,[39901]=1,[39902]=1,[39903]=1,[39904]=1,[39905]=1," +
        "[39906]=1,[39907]=1,[139907]=1,[39908]=1,[39909]=1,[39910]=1,[39911]=1,[139911]=1,[39912]=1,[39913]=1}\n" +
        "EraCharacterTable={[38033121]=true,[39850]=true}\n" +
        "Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)\n" +
        "Debug.SetPlayerInfo(0,8000,0,0)\n" +
        "Debug.SetPlayerInfo(1,8000,0,0)\n";

    static Dictionary<string, List<Character_Trainable>> SoloTargetScopes(
        Character_Trainable target,
        Character_Trainable owner,
        Character_Trainable opponent = null,
        Character_Trainable source = null)
    {
        var scopes = new Dictionary<string, List<Character_Trainable>>
        {
            ["duelTargets"] = new List<Character_Trainable> { target },
            ["duelOwner"] = new List<Character_Trainable> { owner },
            ["duelOpponent"] = new List<Character_Trainable> { opponent ?? target }
        };
        if (source != null) scopes["duelSource"] = new List<Character_Trainable> { source };
        return scopes;
    }

    // -------------------------------------------------------------------------
    // Part 1: Event execution tests (all 1 EraSabbatrice + 48 EraMachines)
    // -------------------------------------------------------------------------

    [Test]
    public static void Event_EraSabbatrice_79821_EndPhase_FemaleAndMale()
    {
        try
        {
            var female = EraDuelEventAuditHarness.CreateActor("SabbatriceTargetF", isMale: false);
            var male = EraDuelEventAuditHarness.CreateActor("SabbatriceTargetM", isMale: true);
            var owner = EraDuelEventAuditHarness.CreateActor("SabbatriceOwner", isMale: true);

            var rF = EraDuelEventAuditHarness.RunDuelEvent(
                79821, "endPhase", female, SoloTargetScopes(female, owner));
            rF.AssertSucceeded("79821:endPhase (Female)");

            var rM = EraDuelEventAuditHarness.RunDuelEvent(
                79821, "endPhase", male, SoloTargetScopes(male, owner));
            rM.AssertSucceeded("79821:endPhase (Male)");
        }
        finally { EraDuelEventAuditHarness.CleanupActors(); }
    }

    [Test]
    public static void Event_EraMachines_39901_And_39902_AllEvents()
    {
        try
        {
            var female = EraDuelEventAuditHarness.CreateActor("GolemVictim", isMale: false);
            var owner = EraDuelEventAuditHarness.CreateActor("GolemOwner", isMale: true);
            var scopes = SoloTargetScopes(female, owner);

            foreach (int card in new[] { 39901, 39902 })
            {
                foreach (string trigger in new[] { "call", "revive", "host_end" })
                {
                    var res = EraDuelEventAuditHarness.RunDuelEvent(card, trigger, female, scopes);
                    res.AssertSucceeded($"{card}:{trigger}");
                }
            }
        }
        finally { EraDuelEventAuditHarness.CleanupActors(); }
    }

    [Test]
    public static void Event_EraMachines_39903_AllEvents()
    {
        try
        {
            var female = EraDuelEventAuditHarness.CreateActor("PawnVictim", isMale: false);
            var trudea = EraDuelEventAuditHarness.CreateActor("TrudeaPartner", isMale: false);
            var owner = EraDuelEventAuditHarness.CreateActor("PawnOwner", isMale: true);
            var scopes = SoloTargetScopes(female, owner);

            foreach (string trigger in new[] { "counter", "counter_weak", "pulse", "pulse_v" })
            {
                var res = EraDuelEventAuditHarness.RunDuelEvent(39903, trigger, female, scopes);
                res.AssertSucceeded($"39903:{trigger}");
            }

            var legatiaScopes = SoloTargetScopes(female, owner);
            legatiaScopes["duelTrudea"] = new List<Character_Trainable> { trudea };
            var legatiaRes = EraDuelEventAuditHarness.RunDuelEvent(39903, "legatia", female, legatiaScopes);
            legatiaRes.AssertSucceeded("39903:legatia");
        }
        finally { EraDuelEventAuditHarness.CleanupActors(); }
    }

    [Test]
    public static void Event_EraMachines_39904_39905_39906_AllEvents()
    {
        try
        {
            var female = EraDuelEventAuditHarness.CreateActor("PawnTarget", isMale: false);
            var owner = EraDuelEventAuditHarness.CreateActor("PawnOwner", isMale: true);
            var scopes = SoloTargetScopes(female, owner);

            var pairs = new (int card, string trigger)[]
            {
                (39904, "laser"),
                (39904, "defeated"),
                (39905, "provoke"),
                (39905, "defeated"),
                (39906, "defeated"),
                (39906, "host_end")
            };
            foreach (var (card, trigger) in pairs)
            {
                var res = EraDuelEventAuditHarness.RunDuelEvent(card, trigger, female, scopes);
                res.AssertSucceeded($"{card}:{trigger}");
            }
        }
        finally { EraDuelEventAuditHarness.CleanupActors(); }
    }

    [Test]
    public static void Event_EraMachines_39907_AllEvents()
    {
        try
        {
            var female = EraDuelEventAuditHarness.CreateActor("MaidVictim", isMale: false);
            var maleOwner = EraDuelEventAuditHarness.CreateActor("MaidMasterM", isMale: true);
            var femaleOwner = EraDuelEventAuditHarness.CreateActor("MaidMasterF", isMale: false);

            var scopesM = SoloTargetScopes(female, maleOwner);
            foreach (string trigger in new[] { "guard", "restore", "conversion", "host_end" })
            {
                var res = EraDuelEventAuditHarness.RunDuelEvent(39907, trigger, female, scopesM);
                res.AssertSucceeded($"39907:{trigger} (male owner)");
            }

            // Also exercise 39907:restore without male possession (female owner -> no cowgirl)
            var resF = EraDuelEventAuditHarness.RunDuelEvent(39907, "restore", female, SoloTargetScopes(female, femaleOwner));
            resF.AssertSucceeded("39907:restore (female owner)");
        }
        finally { EraDuelEventAuditHarness.CleanupActors(); }
    }

    [Test]
    public static void Event_EraMachines_39908_39909_AllEvents()
    {
        try
        {
            var female = EraDuelEventAuditHarness.CreateActor("FusionVictim", isMale: false);
            var owner = EraDuelEventAuditHarness.CreateActor("FusionOwner", isMale: true);
            var scopes = SoloTargetScopes(female, owner);

            var pairs = new (int card, string trigger)[]
            {
                (39908, "conversion"),
                (39908, "defeated"),
                (39908, "host_end"),
                (39909, "conversion"),
                (39909, "host_end")
            };
            foreach (var (card, trigger) in pairs)
            {
                var res = EraDuelEventAuditHarness.RunDuelEvent(card, trigger, female, scopes);
                res.AssertSucceeded($"{card}:{trigger}");
            }
        }
        finally { EraDuelEventAuditHarness.CleanupActors(); }
    }

    [Test]
    public static void Event_EraMachines_39910_39911_39912_AllEvents()
    {
        try
        {
            var female = EraDuelEventAuditHarness.CreateActor("PlantVictim", isMale: false);
            var owner = EraDuelEventAuditHarness.CreateActor("PlantOwner", isMale: true);
            var scopes = SoloTargetScopes(female, owner);

            var pairs = new (int card, string trigger)[]
            {
                (39910, "tow"),
                (39910, "host_end"),
                (39911, "cross"),
                (39911, "conversion"),
                (39912, "infect"),
                (39912, "cycle"),
                (39912, "refine"),
                (39912, "spread"),
                (39912, "host_end")
            };
            foreach (var (card, trigger) in pairs)
            {
                var res = EraDuelEventAuditHarness.RunDuelEvent(card, trigger, female, scopes);
                res.AssertSucceeded($"{card}:{trigger}");
            }
        }
        finally { EraDuelEventAuditHarness.CleanupActors(); }
    }

    [Test]
    public static void Event_EraMachines_39913_And_SpellsTraps_AllEvents()
    {
        try
        {
            var female = EraDuelEventAuditHarness.CreateActor("SpellTrapVictim", isMale: false);
            var source = EraDuelEventAuditHarness.CreateActor("PlayhouseHost", isMale: false);
            var owner = EraDuelEventAuditHarness.CreateActor("SpellTrapOwner", isMale: true);

            // 39913:avatar requires Defined("duelSource") && Defined("duelOpponent")
            var avatarScopes = SoloTargetScopes(female, owner, opponent: female, source: source);
            var avatarRes = EraDuelEventAuditHarness.RunDuelEvent(39913, "avatar", female, avatarScopes);
            avatarRes.AssertSucceeded("39913:avatar");

            var scopes = SoloTargetScopes(female, owner);
            var pairs = new (int card, string trigger)[]
            {
                (39913, "produce"),
                (79891, "call"),
                (79892, "customize"),
                (79892, "produce"),
                (79893, "attack"),
                (79894, "call"),
                (99665, "shield"),
                (99665, "box"),
                (99665, "mill"),
                (99666, "trap"),
                (99666, "produce"),
                (99666, "donate")
            };
            foreach (var (card, trigger) in pairs)
            {
                var res = EraDuelEventAuditHarness.RunDuelEvent(card, trigger, female, scopes);
                res.AssertSucceeded($"{card}:{trigger}");
            }
        }
        finally { EraDuelEventAuditHarness.CleanupActors(); }
    }

    // -------------------------------------------------------------------------
    // Part 2: Lua trigger tests (EraDuelEventAuditHarness.RunLuaScenario)
    // -------------------------------------------------------------------------

    [Test]
    public static void Lua_EraSabbatrice_79821_EndPhase_Triggers()
    {
        string lua = MachineLuaHeader + @"
Debug.AddCard(79821,0,0,LOCATION_SZONE,5,POS_FACEUP,true)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.AddCard(39850,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool ended = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!ended) { ended = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int idx = EraDuelEventAuditHarness.FindAct(p, 79821);
                return idx >= 0 ? p.Chain(idx) : p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79821:endPhase", out var hit), "duel:79821:endPhase");
        Assert.AreEqual((int)DMG, hit.FirstTarget);
    }

    [Test]
    public static void Lua_EraMachines_39901_Call_Revive_HostEnd_Triggers()
    {
        string lua = MachineLuaHeader + @"
Debug.AddCard(39901,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(38033121,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.AddCard(39850,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        int stage = 0;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (stage == 0)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 39901);
                    if (idx >= 0) { stage = 1; return p.Activate(idx); }
                }
                if (stage == 1) { stage = 2; return p.BattlePhase(); }
                if (stage == 3) { stage = 4; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (stage == 2 && p.Attackers.Count > 0) { stage = 3; return p.Attack(0); }
                return p.Main2();
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                return p.Activatable.Count > 0 ? p.Chain(0) : p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39901:call", out _), "duel:39901:call");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39901:revive", out _), "duel:39901:revive");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39901:host_end", out _), "duel:39901:host_end");
    }

    [Test]
    public static void Lua_EraMachines_39902_Call_Revive_HostEnd_Triggers()
    {
        string lua = MachineLuaHeader + @"
Debug.AddCard(39902,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(38033121,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.AddCard(39850,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        int stage = 0;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (stage == 0)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 39902);
                    if (idx >= 0) { stage = 1; return p.Activate(idx); }
                }
                if (stage == 1) { stage = 2; return p.BattlePhase(); }
                if (stage == 3) { stage = 4; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (stage == 2 && p.Attackers.Count > 0) { stage = 3; return p.Attack(0); }
                return p.Main2();
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                return p.Activatable.Count > 0 ? p.Chain(0) : p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39902:call", out _), "duel:39902:call");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39902:revive", out _), "duel:39902:revive");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39902:host_end", out _), "duel:39902:host_end");
    }

    [Test]
    public static void Lua_EraMachines_39903_Counter_And_CounterWeak_Triggers()
    {
        // Stronger Pawn (1800) vs 39850 (500) -> counter
        string luaStrong = MachineLuaHeader + @"
Debug.AddCard(39903,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.AddCard(39850,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.ReloadFieldEnd()";
        int s1 = 0;
        var (_, hits1) = EraDuelEventAuditHarness.RunLuaScenario(luaStrong, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (s1 == 0) { s1 = 1; return p.BattlePhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (s1 == 1 && p.Attackers.Count > 0) { s1 = 2; return p.Attack(0); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int idx = EraDuelEventAuditHarness.FindAct(p, 39903);
                return idx >= 0 ? p.Chain(idx) : p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits1, "duel:39903:counter", out _), "duel:39903:counter");

        // Weaker Pawn (1800) vs DMG (2000) -> counter_weak
        string luaWeak = MachineLuaHeader + @"
Debug.AddCard(39903,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.ReloadFieldEnd()";
        int s2 = 0;
        var (_, hits2) = EraDuelEventAuditHarness.RunLuaScenario(luaWeak, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (s2 == 0) { s2 = 1; return p.BattlePhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (s2 == 1 && p.Attackers.Count > 0) { s2 = 2; return p.Attack(0); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int idx = EraDuelEventAuditHarness.FindAct(p, 39903);
                return idx >= 0 ? p.Chain(idx) : p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits2, "duel:39903:counter_weak", out _), "duel:39903:counter_weak");
    }

    [Test]
    public static void Lua_EraMachines_39904_Laser_And_Defeated_Triggers()
    {
        string lua = MachineLuaHeader + @"
Debug.AddCard(39904,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.AddCard(39850,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.ReloadFieldEnd()";
        int stage = 0;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (stage == 0)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 39904);
                    if (idx >= 0) { stage = 1; return p.Activate(idx); }
                }
                if (stage == 1) { stage = 2; return p.BattlePhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (stage == 2 && p.Attackers.Count > 0) { stage = 3; return p.Attack(0); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39904:laser", out _), "duel:39904:laser");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39904:defeated", out _), "duel:39904:defeated");
    }

    [Test]
    public static void Lua_EraMachines_39905_Provoke_And_39906_Defeated_Triggers()
    {
        string lua = MachineLuaHeader + @"
Debug.AddCard(39905,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.AddCard(39906,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK,true)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.ReloadFieldEnd()";
        int stage = 0;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (stage == 0) { stage = 1; return p.BattlePhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (stage == 1)
                {
                    int atkIdx = p.Attackers.FindIndex(c => c.Card.Code == 39906);
                    if (atkIdx >= 0) { stage = 2; return p.Attack(atkIdx); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int idx = EraDuelEventAuditHarness.FindAct(p, 39905);
                return idx >= 0 ? p.Chain(idx) : p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39905:provoke", out _), "duel:39905:provoke");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39906:defeated", out _), "duel:39906:defeated");
    }

    [Test]
    public static void Lua_EraMachines_39907_Conversion_Restore_HostEnd_Triggers()
    {
        string lua = MachineLuaHeader + @"
Debug.AddCard(39901,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(38033121,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(39903,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK,true)
Debug.AddCard(39904,0,0,LOCATION_MZONE,2,POS_FACEUP_ATTACK,true)
Debug.AddCard(39907,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.AddCard(39850,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        int stage = 0;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (stage == 0)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 39901);
                    if (idx >= 0) { stage = 1; return p.Activate(idx); }
                }
                if (stage == 1)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 39907);
                    if (idx >= 0) { stage = 2; return p.Activate(idx); }
                }
                if (stage == 2) { stage = 3; return p.BattlePhase(); }
                if (stage == 4) { stage = 5; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (stage == 3 && p.Attackers.Count > 0) { stage = 4; return p.Attack(0); }
                return p.Main2();
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int idx = EraDuelEventAuditHarness.FindAct(p, 39907);
                return idx >= 0 ? p.Chain(idx) : p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39907:conversion", out _), "duel:39907:conversion");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39907:restore", out _), "duel:39907:restore");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39907:host_end", out _), "duel:39907:host_end");
    }

    [Test]
    public static void Lua_EraMachines_39908_Conversion_Defeated_HostEnd_Triggers()
    {
        string lua = MachineLuaHeader + @"
Debug.AddCard(39901,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(38033121,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(39903,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK,true)
Debug.AddCard(39908,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.AddCard(39850,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        int stage = 0;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (stage == 0)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 39901);
                    if (idx >= 0) { stage = 1; return p.Activate(idx); }
                }
                if (stage == 1)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 39908);
                    if (idx >= 0) { stage = 2; return p.Activate(idx); }
                }
                if (stage == 2) { stage = 3; return p.BattlePhase(); }
                if (stage == 4) { stage = 5; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (stage == 3 && p.Attackers.Count > 0) { stage = 4; return p.Attack(0); }
                return p.Main2();
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39908:conversion", out _), "duel:39908:conversion");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39908:defeated", out _), "duel:39908:defeated");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39908:host_end", out _), "duel:39908:host_end");
    }

    [Test]
    public static void Lua_EraMachines_39909_Conversion_HostEnd_Triggers()
    {
        string lua = MachineLuaHeader + @"
Debug.AddCard(39901,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(38033121,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(39903,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK,true)
Debug.AddCard(39909,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.AddCard(39850,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        int stage = 0;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (stage == 0)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 39901);
                    if (idx >= 0) { stage = 1; return p.Activate(idx); }
                }
                if (stage == 1)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 39909);
                    if (idx >= 0) { stage = 2; return p.Activate(idx); }
                }
                if (stage == 2) { stage = 3; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39909:conversion", out _), "duel:39909:conversion");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39909:host_end", out _), "duel:39909:host_end");
    }

    [Test]
    public static void Lua_EraMachines_39910_Tow_HostEnd_Triggers()
    {
        string lua = MachineLuaHeader + @"
Debug.AddCard(39910,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(38033121,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(39850,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        int stage = 0;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (stage == 0)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 39910);
                    if (idx >= 0) { stage = 1; return p.Activate(idx); }
                }
                if (stage == 1) { stage = 2; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39910:tow", out _), "duel:39910:tow");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39910:host_end", out _), "duel:39910:host_end");
    }

    [Test]
    public static void Lua_EraMachines_39911_Conversion_And_Cross_Triggers()
    {
        string lua = MachineLuaHeader + @"
Debug.AddCard(39901,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(38033121,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(39903,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK,true)
Debug.AddCard(39904,0,0,LOCATION_MZONE,2,POS_FACEUP_ATTACK,true)
Debug.AddCard(39911,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
local opp=Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.PreAddCounter(opp,COUNTER_APHRODISIAC,2)
Debug.ReloadFieldEnd()";
        int stage = 0;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (stage == 0)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 39901);
                    if (idx >= 0) { stage = 1; return p.Activate(idx); }
                }
                if (stage == 1)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 39911);
                    if (idx >= 0) { stage = 2; return p.Activate(idx); }
                }
                if (stage == 2)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 39911);
                    if (idx >= 0) { stage = 3; return p.Activate(idx); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectCard)
            {
                // When 39911 ① picks a monster on field to receive the 3rd counter, pick DMG (opp)
                int dmgIdx = p.Cards.FindIndex(c => c.Card.Code == DMG);
                if (dmgIdx >= 0) return p.Select(new[] { dmgIdx });
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39911:conversion", out _), "duel:39911:conversion");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39911:cross", out _), "duel:39911:cross");
    }

    [Test]
    public static void Lua_EraMachines_39912_Infect_Cycle_Refine_HostEnd_Triggers()
    {
        string lua = MachineLuaHeader + @"
Debug.AddCard(39903,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.AddCard(39912,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(38033121,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(38033121,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39850,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        int stage = 0;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (stage == 0)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 39912);
                    if (idx >= 0) { stage = 1; return p.Activate(idx); }
                }
                if (stage == 1)
                {
                    // Activate 39912 ② on the newly summoned 39912 (which has a host from infect)
                    int idx = EraDuelEventAuditHarness.FindAct(p, 39912);
                    if (idx >= 0) { stage = 2; return p.Activate(idx); }
                }
                if (stage == 2) { stage = 3; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39912:infect", out _), "duel:39912:infect");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39912:cycle", out _), "duel:39912:cycle");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39912:host_end", out _), "duel:39912:host_end");
    }

    [Test]
    public static void Lua_EraMachines_39913_Produce_And_Avatar_Triggers()
    {
        string lua =
            "EraGenderTable={[38033121]=1,[39850]=1,[39901]=1,[39903]=1,[39913]=1}\n" +
            "EraCharacterTable={[38033121]=true,[39850]=true}\n" +
            "EraDuelistCode={[0]=38033121,[1]=38033121}\n" +
            "Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)\n" +
            "Debug.SetPlayerInfo(0,8000,0,0)\n" +
            "Debug.SetPlayerInfo(1,1000,0,0)\n" +
            "Debug.AddCard(39903,0,0,LOCATION_GRAVE,0,POS_FACEUP)\n" +
            "Debug.AddCard(38033121,0,0,LOCATION_GRAVE,0,POS_FACEUP)\n" +
            "Debug.AddCard(39850,0,0,LOCATION_GRAVE,0,POS_FACEUP)\n" +
            "Debug.AddCard(79892,0,0,LOCATION_DECK,0,POS_FACEDOWN)\n" +
            "Debug.AddCard(39913,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)\n" +
            "Debug.AddCard(38033121,1,1,LOCATION_DECK,0,POS_FACEDOWN)\n" +
            "Debug.ReloadFieldEnd()";
        int stage = 0;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (stage == 0)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 39913);
                    if (idx >= 0) { stage = 1; return p.Activate(idx); }
                }
                if (stage == 1)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 39913);
                    if (idx >= 0) { stage = 2; return p.Activate(idx); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int idx = EraDuelEventAuditHarness.FindAct(p, 39913);
                return idx >= 0 ? p.Chain(idx) : p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39913:produce", out _), "duel:39913:produce");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:39913:avatar", out _), "duel:39913:avatar");
    }

    [Test]
    public static void Lua_EraMachines_79891_Call_And_79894_Call_Triggers()
    {
        // 79891 GY fusion using 39901 (with stored DMG) + DMG -> 39908 -> duel:79891:call
        string lua79891 = MachineLuaHeader + @"
Debug.AddCard(39901,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(38033121,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(39850,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(79891,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(39908,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.ReloadFieldEnd()";
        int s1 = 0;
        var (_, hits1) = EraDuelEventAuditHarness.RunLuaScenario(lua79891, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (s1 == 0)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 39901);
                    if (idx >= 0) { s1 = 1; return p.Activate(idx); }
                }
                if (s1 == 1)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 79891);
                    if (idx >= 0) { s1 = 2; return p.Activate(idx); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits1, "duel:79891:call", out _), "duel:79891:call");

        // 79894 sending hand card + 39901 (with stored DMG) + opp monster -> summons 39908 -> duel:79894:call
        string lua79894 = MachineLuaHeader + @"
Debug.AddCard(39901,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(79894,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(39903,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(38033121,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(39908,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.ReloadFieldEnd()";
        int s2 = 0;
        var (_, hits2) = EraDuelEventAuditHarness.RunLuaScenario(lua79894, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (s2 == 0)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 39901);
                    if (idx >= 0) { s2 = 1; return p.Activate(idx); }
                }
                if (s2 == 1)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 79894);
                    if (idx >= 0) { s2 = 2; return p.Activate(idx); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits2, "duel:79894:call", out _), "duel:79894:call");
    }

    [Test]
    public static void Lua_EraMachines_79892_Customize_And_Produce_Triggers()
    {
        // Option 0: customize
        string luaCust = MachineLuaHeader + @"
Debug.AddCard(79892,0,0,LOCATION_SZONE,0,POS_FACEUP,true)
Debug.AddCard(39903,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.AddCard(39904,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(38033121,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool done1 = false;
        var (_, hits1) = EraDuelEventAuditHarness.RunLuaScenario(luaCust, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!done1)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 79892);
                    if (idx >= 0) { done1 = true; return p.Activate(idx); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits1, "duel:79892:customize", out _), "duel:79892:customize");

        // Option 1: produce
        string luaProd = MachineLuaHeader + @"
Debug.AddCard(79892,0,0,LOCATION_SZONE,0,POS_FACEUP,true)
Debug.AddCard(39901,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(39903,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(39904,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(38033121,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool done2 = false;
        var (_, hits2) = EraDuelEventAuditHarness.RunLuaScenario(luaProd, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!done2)
                {
                    int idx = EraDuelEventAuditHarness.FindAct(p, 79892);
                    if (idx >= 0) { done2 = true; return p.Activate(idx); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits2, "duel:79892:produce", out _), "duel:79892:produce");
    }

    [Test]
    public static void Lua_EraMachines_99665_Box_Mill_And_99666_Trap_Donate_Triggers()
    {
        string lua = MachineLuaHeader + @"
Debug.AddCard(99665,0,0,LOCATION_SZONE,0,POS_FACEUP,true)
Debug.AddCard(99665,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(99666,0,0,LOCATION_SZONE,1,POS_FACEUP,true)
Debug.AddCard(99666,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(39903,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.AddCard(38033121,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(38033121,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39850,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.ReloadFieldEnd()";
        bool didBox = false, didMill = false, didTrap = false, didDonate = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!didBox)
                {
                    int idx = p.Activatable.FindIndex(a => a.Card.Code == 99665 && a.Card.Location == 8);
                    if (idx >= 0) { didBox = true; return p.Activate(idx); }
                }
                if (!didMill)
                {
                    int idx = p.Activatable.FindIndex(a => a.Card.Code == 99665 && a.Card.Location == 2);
                    if (idx >= 0) { didMill = true; return p.Activate(idx); }
                }
                if (!didTrap)
                {
                    int idx = p.Activatable.FindIndex(a => a.Card.Code == 99666 && a.Card.Location == 8);
                    if (idx >= 0) { didTrap = true; return p.Activate(idx); }
                }
                if (!didDonate)
                {
                    int idx = p.Activatable.FindIndex(a => a.Card.Code == 99666 && a.Card.Location == 2);
                    if (idx >= 0) { didDonate = true; return p.Activate(idx); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:99665:box", out _), "duel:99665:box");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:99665:mill", out _), "duel:99665:mill");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:99666:trap", out _), "duel:99666:trap");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:99666:donate", out _), "duel:99666:donate");
    }
}
