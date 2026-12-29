using System;
using System.Collections.Generic;
using System.Linq;
using MistEra.Duels.Ocg;
using NUnit.Framework;

/// <summary>
/// End-to-end EditMode audit tests for:
/// - EraMindControl (22 events)
/// - EraMindControlSupport (10 events)
/// - EraSealedToys (14 events)
/// Covers all 46 events via EraDuelEventAuditHarness.RunDuelEvent(...) + AssertSucceeded(...),
/// including MindControl continuation/broadcast/bonusPreview branches, and live OcgDuel Lua
/// scenarios via EraDuelEventAuditHarness.RunLuaScenario(...) verifying every Era.Trigger /
/// Stage.Notify emission.
/// </summary>
public class EraAudit_MindControlSealedToysChecks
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
        sb.Append("EraGenderTable={[1]=2,[2]=1,");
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
    // PART 1: EraMindControl — All 22 Events
    // =========================================================================

    [Test]
    public void MindControl_SoloCommands_79840_To_79847_AndContinuations_Succeed()
    {
        int[] soloIds = { 79840, 79841, 79842, 79843, 79844, 79845, 79846, 79847 };
        foreach (int id in soloIds)
        {
            var owner = EraDuelEventAuditHarness.CreateActor($"Owner_{id}", isMale: false);
            var opp = EraDuelEventAuditHarness.CreateActor($"Opp_{id}", isMale: true);

            // Standard activation (copies = 1)
            var r = EraDuelEventAuditHarness.RunDuelEvent(id, "control", owner, MakeScopes(owner, opp), Counters(1));
            r.AssertSucceeded($"EraDuel_{id}_control");

            // Continuation + Channel broadcast (0x10000) + 3 copies (bonusPreview)
            // Exercises start EventEntry_Branch routing mcContinuation=1 -> resolve
            var rCont = EraDuelEventAuditHarness.RunDuelEvent(id, "control", owner, MakeScopes(owner, opp), Counters(3 + 0x10000));
            rCont.AssertSucceeded($"EraDuel_{id}_control (continuation+broadcast+bonus)");
        }
    }

    [Test]
    public void MindControl_PairedCommands_79848_To_79857_AndContinuations_Succeed()
    {
        int[] pairedIds = { 79848, 79853, 79854, 79855, 79857 };
        foreach (int id in pairedIds)
        {
            var owner = EraDuelEventAuditHarness.CreateActor($"Owner_{id}", isMale: false);
            var opp = EraDuelEventAuditHarness.CreateActor($"Opp_{id}", isMale: true);

            var r = EraDuelEventAuditHarness.RunDuelEvent(id, "control", owner, MakeScopes(owner, opp), Counters(1));
            r.AssertSucceeded($"EraDuel_{id}_control");

            // Continuation + Channel broadcast + 3 copies (bonusPreview)
            var rCont = EraDuelEventAuditHarness.RunDuelEvent(id, "control", owner, MakeScopes(owner, opp), Counters(3 + 0x10000));
            rCont.AssertSucceeded($"EraDuel_{id}_control (continuation+broadcast+bonus)");
        }
    }

    [Test]
    public void MindControl_Expose_Overload_Massage_Contaminate_Succeed()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("MaleOwner", isMale: true);
        var femOwner = EraDuelEventAuditHarness.CreateActor("FemOwner", isMale: false);
        var femOpp = EraDuelEventAuditHarness.CreateActor("FemOpp", isMale: false);

        // 59840_expose
        EraDuelEventAuditHarness.RunDuelEvent(59840, "expose", femOpp, MakeScopes(maleOwner, femOpp), Counters(2))
            .AssertSucceeded("EraDuel_59840_expose");

        // 99737_expose
        EraDuelEventAuditHarness.RunDuelEvent(99737, "expose", femOpp, MakeScopes(maleOwner, femOpp), Counters(3))
            .AssertSucceeded("EraDuel_99737_expose");

        // 79850_overload
        EraDuelEventAuditHarness.RunDuelEvent(79850, "overload", femOpp, MakeScopes(maleOwner, femOpp), Counters(5))
            .AssertSucceeded("EraDuel_79850_overload");

        // 79885_massage (plain + channel + candle)
        EraDuelEventAuditHarness.RunDuelEvent(79885, "massage", maleOwner, MakeScopes(maleOwner, femOpp), Counters(20))
            .AssertSucceeded("EraDuel_79885_massage");
        EraDuelEventAuditHarness.RunDuelEvent(79885, "massage", maleOwner, MakeScopes(maleOwner, femOpp), Counters(20 + 0x10000 + 0x20000))
            .AssertSucceeded("EraDuel_79885_massage (channel+candle)");

        // 79885_contaminate
        EraDuelEventAuditHarness.RunDuelEvent(79885, "contaminate", femOwner, MakeScopes(femOwner, femOpp), Counters(2))
            .AssertSucceeded("EraDuel_79885_contaminate");
    }

    [Test]
    public void MindControl_99730_All4Events_Succeed()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("MaleOwner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var target = EraDuelEventAuditHarness.CreateActor("TargetFemale", isMale: false);

        foreach (string trig in new[] { "take_oral", "take_breast", "take_ride", "flip" })
        {
            var r = EraDuelEventAuditHarness.RunDuelEvent(99730, trig, target, MakeScopes(maleOwner, opp, null, target), Counters(3));
            r.AssertSucceeded($"EraDuel_99730_{trig}");
        }
    }

    // =========================================================================
    // PART 2: EraMindControlSupport — All 10 Events
    // =========================================================================

    [Test]
    public void MindControlSupport_79884_SquatAndRoom_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Owner", isMale: true);
        var femOpp = EraDuelEventAuditHarness.CreateActor("FemOpp", isMale: false);
        var maleOpp = EraDuelEventAuditHarness.CreateActor("MaleOpp", isMale: true);
        var futaOpp = EraDuelEventAuditHarness.CreateActor("FutaOpp", futanari: true);

        // 79884_squat (Female, Male, Futanari, + broadcast)
        EraDuelEventAuditHarness.RunDuelEvent(79884, "squat", femOpp, MakeScopes(owner, femOpp), Counters(100))
            .AssertSucceeded("EraDuel_79884_squat (Female)");
        EraDuelEventAuditHarness.RunDuelEvent(79884, "squat", maleOpp, MakeScopes(owner, maleOpp), Counters(100 + 0x10000))
            .AssertSucceeded("EraDuel_79884_squat (Male+Broadcast)");
        EraDuelEventAuditHarness.RunDuelEvent(79884, "squat", futaOpp, MakeScopes(owner, futaOpp), Counters(100))
            .AssertSucceeded("EraDuel_79884_squat (Futanari)");

        // 79884_room (Female, + broadcast)
        EraDuelEventAuditHarness.RunDuelEvent(79884, "room", femOpp, MakeScopes(owner, femOpp), Counters(100))
            .AssertSucceeded("EraDuel_79884_room");
        EraDuelEventAuditHarness.RunDuelEvent(79884, "room", femOpp, MakeScopes(owner, femOpp), Counters(2000 + 0x10000))
            .AssertSucceeded("EraDuel_79884_room (Broadcast)");
    }

    [Test]
    public void MindControlSupport_99631_179813_199631_All8Events_Succeed()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("MaleOwner", isMale: true);
        var femOwner = EraDuelEventAuditHarness.CreateActor("FemOwner", isMale: false);
        var maleOpp = EraDuelEventAuditHarness.CreateActor("MaleOpp", isMale: true);
        var femOpp = EraDuelEventAuditHarness.CreateActor("FemOpp", isMale: false);
        var target = EraDuelEventAuditHarness.CreateActor("TargetFemale", isMale: false);

        // 99631_convert (single + multi skipOpening)
        EraDuelEventAuditHarness.RunDuelEvent(99631, "convert", target, MakeScopes(maleOwner, femOpp, null, target), Counters(1))
            .AssertSucceeded("EraDuel_99631_convert (single)");
        EraDuelEventAuditHarness.RunDuelEvent(99631, "convert", target, MakeScopes(maleOwner, femOpp, null, target),
            Counters(2, ("skipOpening", "1")))
            .AssertSucceeded("EraDuel_99631_convert (multi+skipOpening)");

        // 99631_convert_solo
        EraDuelEventAuditHarness.RunDuelEvent(99631, "convert_solo", target, MakeScopes(femOwner, femOpp, null, target), Counters(1))
            .AssertSucceeded("EraDuel_99631_convert_solo");

        // 179813_pulse
        EraDuelEventAuditHarness.RunDuelEvent(179813, "pulse", target, MakeScopes(femOpp, maleOwner, null, target), Counters(2))
            .AssertSucceeded("EraDuel_179813_pulse");

        // 199631_endPhase (tests com_sex_oral_kiss_tongue with ignoreRequireExisting:true)
        EraDuelEventAuditHarness.RunDuelEvent(199631, "endPhase", femOwner, MakeScopes(femOwner, maleOpp), Counters(1))
            .AssertSucceeded("EraDuel_199631_endPhase");

        // 199631_battle
        EraDuelEventAuditHarness.RunDuelEvent(199631, "battle", femOwner, MakeScopes(femOwner, maleOpp), Counters(2))
            .AssertSucceeded("EraDuel_199631_battle");

        // 199631_direct (owner attacker + target attacker)
        EraDuelEventAuditHarness.RunDuelEvent(199631, "direct", femOwner, MakeScopes(femOwner, maleOpp),
            Counters(500, ("mcAttackerSide", "owner")))
            .AssertSucceeded("EraDuel_199631_direct (owner)");
        EraDuelEventAuditHarness.RunDuelEvent(199631, "direct", femOwner, MakeScopes(femOwner, maleOpp), Counters(500))
            .AssertSucceeded("EraDuel_199631_direct (target)");

        // 199631_directRide
        EraDuelEventAuditHarness.RunDuelEvent(199631, "directRide", femOwner, MakeScopes(femOwner, maleOpp), Counters(500))
            .AssertSucceeded("EraDuel_199631_directRide");

        // 199631_directSolo
        EraDuelEventAuditHarness.RunDuelEvent(199631, "directSolo", femOwner, MakeScopes(femOwner, femOpp), Counters(500))
            .AssertSucceeded("EraDuel_199631_directSolo");
    }

    // =========================================================================
    // PART 3: EraSealedToys — All 14 Events
    // =========================================================================

    [Test]
    public void SealedToys_All14Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Owner", isMale: true);
        var femOpp = EraDuelEventAuditHarness.CreateActor("FemOpp", isMale: false);

        // 5 equip events
        var equipPairs = new[]
        {
            (79640, "gag"),
            (79641, "milker"),
            (79642, "clit_sucker"),
            (79643, "vibrator"),
            (79644, "anal_plug"),
        };
        foreach (var (id, trig) in equipPairs)
        {
            EraDuelEventAuditHarness.RunDuelEvent(id, trig, femOpp, MakeScopes(owner, femOpp), Counters(2))
                .AssertSucceeded($"EraDuel_{id}_{trig}");
        }

        // 5 pulse events
        var pulsePairs = new[]
        {
            (79640, "gag_pulse"),
            (79641, "milker_pulse"),
            (79642, "clit_sucker_pulse"),
            (79643, "vibrator_pulse"),
            (79644, "anal_plug_pulse"),
        };
        foreach (var (id, trig) in pulsePairs)
        {
            EraDuelEventAuditHarness.RunDuelEvent(id, trig, femOpp, MakeScopes(owner, femOpp), Counters(3))
                .AssertSucceeded($"EraDuel_{id}_{trig}");
        }

        // Finale: 79640_break_duelist (5 independent device APs)
        EraDuelEventAuditHarness.RunDuelEvent(79640, "break_duelist", femOpp, MakeScopes(owner, femOpp), Counters(5))
            .AssertSucceeded("EraDuel_79640_break_duelist");

        // 3 narration-only cue events
        EraDuelEventAuditHarness.RunDuelEvent(79642, "discard", femOpp, MakeScopes(owner, femOpp), Counters(0))
            .AssertSucceeded("EraDuel_79642_discard");
        EraDuelEventAuditHarness.RunDuelEvent(79643, "negate", femOpp, MakeScopes(owner, femOpp), Counters(0))
            .AssertSucceeded("EraDuel_79643_negate");
        EraDuelEventAuditHarness.RunDuelEvent(79644, "negate_attack", femOpp, MakeScopes(owner, femOpp), Counters(0))
            .AssertSucceeded("EraDuel_79644_negate_attack");
    }

    // =========================================================================
    // PART 4: Live OcgDuel Lua Trigger Tests — EraMindControl & Support
    // =========================================================================

    [Test]
    public void Lua_MindControl_All13CommandSpells_EmitControl()
    {
        int[] ids = { 79840, 79841, 79842, 79843, 79844, 79845, 79846, 79847, 79848, 79853, 79854, 79855, 79857 };
        foreach (int id in ids)
        {
            string lua = WrapLua($"Debug.AddCard({id},0,0,LOCATION_HAND,0,POS_FACEDOWN)");
            bool activated = false;
            var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
            {
                if (p.Kind == OcgPromptKind.IdleCommand)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, (uint)id);
                    if (!activated && act >= 0) { activated = true; return p.Activate(act); }
                    return null;
                }
                return EraDuelEventAuditHarness.DefaultSelect(p);
            });
            Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, $"duel:{id}:control", out var _),
                $"Expected duel:{id}:control; got: {string.Join(", ", hits.Select(h => h.Id))}");
        }
    }

    [Test]
    public void Lua_MindControl_59840_Expose_And_79850_Overload_And_99737_Expose()
    {
        // 59840_expose: Link Summon Link-3 59840 with 3 monsters (including MC monster 39870) while opp GY has 79840
        string lua59840 = WrapLua(
            "Debug.AddCard(59840,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)\n" +
            "Debug.AddCard(39870,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)\n" +
            "Debug.AddCard(39871,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)\n" +
            "Debug.AddCard(39872,0,0,LOCATION_MZONE,2,POS_FACEUP_ATTACK)\n" +
            "Debug.AddCard(79840,1,1,LOCATION_GRAVE,0,POS_FACEUP)\n" +
            "Debug.AddCard(79841,1,1,LOCATION_HAND,0,POS_FACEDOWN)\n" +
            "Debug.AddCard(79842,1,1,LOCATION_DECK,0,POS_FACEDOWN)");
        bool summoned = false;
        var (_, hits59840) = EraDuelEventAuditHarness.RunLuaScenario(lua59840, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int sp = EraDuelEventAuditHarness.FindSpSummon(p, 59840);
                if (!summoned && sp >= 0) { summoned = true; return p.SpSummon(sp); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits59840, "duel:59840:expose", out _),
            $"Expected duel:59840:expose; got: {string.Join(", ", hits59840.Select(h => h.Id))}");

        // 79850_overload: Field Zone is LOCATION_SZONE, seq 5; 10 MC cards in opp GY
        var sb79850 = new System.Text.StringBuilder("Debug.AddCard(79850,0,0,LOCATION_SZONE,5,POS_FACEUP)\n");
        for (int i = 0; i < 10; i++) sb79850.Append($"Debug.AddCard(79840,1,1,LOCATION_GRAVE,{i},POS_FACEUP)\n");
        bool activated79850 = false;
        var (_, hits79850) = EraDuelEventAuditHarness.RunLuaScenario(WrapLua(sb79850.ToString()), (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int act = EraDuelEventAuditHarness.FindAct(p, 79850);
                if (!activated79850 && act >= 0) { activated79850 = true; return p.Activate(act); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits79850, "duel:79850:overload", out _),
            $"Expected duel:79850:overload; got: {string.Join(", ", hits79850.Select(h => h.Id))}");

        // 99737_expose: face-up in LOCATION_SZONE + 2 MC spells in opp GY
        string lua99737 = WrapLua(
            "Debug.AddCard(99737,0,0,LOCATION_SZONE,0,POS_FACEUP)\n" +
            "Debug.AddCard(79840,1,1,LOCATION_GRAVE,0,POS_FACEUP)\n" +
            "Debug.AddCard(79841,1,1,LOCATION_GRAVE,1,POS_FACEUP)");
        bool activated99737 = false;
        var (_, hits99737) = EraDuelEventAuditHarness.RunLuaScenario(lua99737, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int act = EraDuelEventAuditHarness.FindAct(p, 99737);
                if (!activated99737 && act >= 0) { activated99737 = true; return p.Activate(act); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits99737, "duel:99737:expose", out _),
            $"Expected duel:99737:expose; got: {string.Join(", ", hits99737.Select(h => h.Id))}");
    }

    [Test]
    public void Lua_MindControl_79885_MassageAndContaminate()
    {
        string lua = WrapLua(
            "Debug.AddCard(79885,0,0,LOCATION_HAND,0,POS_FACEDOWN)\n" +
            "Debug.AddCard(14169843,0,0,LOCATION_GRAVE,0,POS_FACEUP)",
            "Duel.RegisterFlagEffect(1,79859,0,0,1,15)");
        int step = 0;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int act = EraDuelEventAuditHarness.FindAct(p, 79885);
                if (step < 2 && act >= 0) { step++; return p.Activate(act); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79885:massage", out _),
            $"Expected duel:79885:massage; got: {string.Join(", ", hits.Select(h => h.Id))}");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79885:contaminate", out _),
            $"Expected duel:79885:contaminate; got: {string.Join(", ", hits.Select(h => h.Id))}");
    }

    [Test]
    public void Lua_MindControl_99730_TakeAndFlip()
    {
        // Take control branch (with tribute monster on P0 field, option 0 = take)
        string luaTake = WrapLua(
            "Debug.AddCard(99730,0,0,LOCATION_SZONE,0,POS_FACEDOWN)\n" +
            "Debug.AddCard(39870,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)\n" +
            "Debug.AddCard(36326160,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)");
        bool actTake = false;
        var (_, hitsTake) = EraDuelEventAuditHarness.RunLuaScenario(luaTake, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int act = EraDuelEventAuditHarness.FindAct(p, 99730);
                if (!actTake && act >= 0) { actTake = true; return p.Activate(act); }
                return null;
            }
            if (p.Kind == OcgPromptKind.Option) return p.Choose(0);
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        bool anyTake = hitsTake.Any(h => h.Id is "duel:99730:take_oral" or "duel:99730:take_breast" or "duel:99730:take_ride");
        Assert.IsTrue(anyTake, $"Expected duel:99730:take_*; got: {string.Join(", ", hitsTake.Select(h => h.Id))}");

        // Flip branch (no tribute monster on P0 field -> only flip is valid)
        string luaFlip = WrapLua(
            "Debug.AddCard(99730,0,0,LOCATION_SZONE,0,POS_FACEDOWN)\n" +
            "Debug.AddCard(36326160,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)");
        bool actFlip = false;
        var (_, hitsFlip) = EraDuelEventAuditHarness.RunLuaScenario(luaFlip, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int act = EraDuelEventAuditHarness.FindAct(p, 99730);
                if (!actFlip && act >= 0) { actFlip = true; return p.Activate(act); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsFlip, "duel:99730:flip", out _),
            $"Expected duel:99730:flip; got: {string.Join(", ", hitsFlip.Select(h => h.Id))}");
    }

    [Test]
    public void Lua_MindControlSupport_79884_SquatAndRoom()
    {
        // Squat (no 79608)
        string luaSquat = WrapLua(
            "Debug.AddCard(79884,0,0,LOCATION_SZONE,0,POS_FACEUP)\n" +
            "Debug.AddCard(79840,0,0,LOCATION_HAND,0,POS_FACEDOWN)");
        bool act1 = false;
        var (_, hitsSquat) = EraDuelEventAuditHarness.RunLuaScenario(luaSquat, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int act = EraDuelEventAuditHarness.FindAct(p, 79840);
                if (!act1 && act >= 0) { act1 = true; return p.Activate(act); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsSquat, "duel:79884:squat", out _),
            $"Expected duel:79884:squat; got: {string.Join(", ", hitsSquat.Select(h => h.Id))}");

        // Room (with 79608 face-up in SZONE)
        string luaRoom = WrapLua(
            "Debug.AddCard(79884,0,0,LOCATION_SZONE,0,POS_FACEUP)\n" +
            "Debug.AddCard(79608,0,0,LOCATION_SZONE,1,POS_FACEUP)\n" +
            "Debug.AddCard(79840,0,0,LOCATION_HAND,0,POS_FACEDOWN)");
        bool act2 = false;
        var (_, hitsRoom) = EraDuelEventAuditHarness.RunLuaScenario(luaRoom, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int act = EraDuelEventAuditHarness.FindAct(p, 79840);
                if (!act2 && act >= 0) { act2 = true; return p.Activate(act); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsRoom, "duel:79884:room", out _),
            $"Expected duel:79884:room; got: {string.Join(", ", hitsRoom.Select(h => h.Id))}");
    }

    [Test]
    public void Lua_MindControlSupport_99631_Convert_And_179813_Pulse()
    {
        // 99631 converts opp female 36326160 into 179813 in SZONE, then P0 activates ERA spell 79840 from hand -> 179813 pulse!
        var sb = new System.Text.StringBuilder();
        sb.Append("Debug.AddCard(99631,0,0,LOCATION_SZONE,0,POS_FACEDOWN)\n");
        sb.Append("Debug.AddCard(79840,0,0,LOCATION_HAND,0,POS_FACEDOWN)\n");
        sb.Append("Debug.AddCard(39870,0,0,LOCATION_DECK,0,POS_FACEDOWN)\n");
        sb.Append("Debug.AddCard(36326160,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)\n");
        sb.Append("Debug.AddCard(79841,1,1,LOCATION_DECK,0,POS_FACEDOWN)\n");
        for (int i = 0; i < 10; i++) sb.Append($"Debug.AddCard(79840,1,1,LOCATION_GRAVE,{i},POS_FACEUP)\n");

        bool actTrap = false, actSpell = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(WrapLua(sb.ToString()), (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int trap = EraDuelEventAuditHarness.FindAct(p, 99631);
                if (!actTrap && trap >= 0) { actTrap = true; return p.Activate(trap); }
                int spell = EraDuelEventAuditHarness.FindAct(p, 79840);
                if (!actSpell && spell >= 0) { actSpell = true; return p.Activate(spell); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:99631:convert", out _),
            $"Expected duel:99631:convert; got: {string.Join(", ", hits.Select(h => h.Id))}");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:179813:pulse", out _),
            $"Expected duel:179813:pulse; got: {string.Join(", ", hits.Select(h => h.Id))}");
    }

    [Test]
    public void Lua_MindControlSupport_199631_Battle_Direct_EndPhase()
    {
        // P0 has 199631 in GY with stage 3, and 39870 on field to declare a direct attack in Battle Phase, then End Phase
        string lua = WrapLua(
            "Debug.AddCard(199631,0,0,LOCATION_GRAVE,0,POS_FACEUP)\n" +
            "Debug.AddCard(39870,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)",
            "Duel.RegisterFlagEffect(0,99631,0,0,1,3)");
        bool enteredBattle = false, attacked = false, endedTurn = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (p.Player != 0) return null;
                if (!enteredBattle && p.CanBattlePhase) { enteredBattle = true; return p.BattlePhase(); }
                if (!endedTurn) { endedTurn = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!attacked && p.Attackers.Count > 0) { attacked = true; return p.Attack(0); }
                return p.EndPhase();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:199631:battle", out _),
            $"Expected duel:199631:battle; got: {string.Join(", ", hits.Select(h => h.Id))}");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:199631:direct", out _),
            $"Expected duel:199631:direct; got: {string.Join(", ", hits.Select(h => h.Id))}");
        Assert.IsTrue(hits.Any(h => h.Id is "duel:199631:directRide" or "duel:199631:directSolo"),
            $"Expected duel:199631:directRide or directSolo; got: {string.Join(", ", hits.Select(h => h.Id))}");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:199631:endPhase", out _),
            $"Expected duel:199631:endPhase; got: {string.Join(", ", hits.Select(h => h.Id))}");
    }

    // =========================================================================
    // PART 5: Live OcgDuel Lua Trigger Tests — EraSealedToys
    // =========================================================================

    [Test]
    public void Lua_SealedToys_Equip_Pulse_And_BreakDuelist()
    {
        // Activate all 5 toys from hand -> 5 equip triggers, then enter Battle -> 5 pulse triggers, then activate 79640 -> break_duelist!
        string lua = WrapLua(
            "Debug.AddCard(79640,0,0,LOCATION_HAND,0,POS_FACEDOWN)\n" +
            "Debug.AddCard(79641,0,0,LOCATION_HAND,1,POS_FACEDOWN)\n" +
            "Debug.AddCard(79642,0,0,LOCATION_HAND,2,POS_FACEDOWN)\n" +
            "Debug.AddCard(79643,0,0,LOCATION_HAND,3,POS_FACEDOWN)\n" +
            "Debug.AddCard(79644,0,0,LOCATION_HAND,4,POS_FACEDOWN)");
        uint[] toys = { 79640, 79641, 79642, 79643, 79644 };
        int equipped = 0;
        bool enteredBattle = false, broke = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (equipped < toys.Length)
                {
                    int act = EraDuelEventAuditHarness.FindAct(p, toys[equipped]);
                    if (act >= 0) { equipped++; return p.Activate(act); }
                }
                if (!enteredBattle && p.CanBattlePhase) { enteredBattle = true; return p.BattlePhase(); }
                if (!broke)
                {
                    int actWin = EraDuelEventAuditHarness.FindAct(p, 79640);
                    if (actWin >= 0) { broke = true; return p.Activate(actWin); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!broke)
                {
                    int actWin = EraDuelEventAuditHarness.FindAct(p, 79640);
                    if (actWin >= 0) { broke = true; return p.Activate(actWin); }
                }
                return p.Main2();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        string[] expected =
        {
            "duel:79640:gag", "duel:79641:milker", "duel:79642:clit_sucker", "duel:79643:vibrator", "duel:79644:anal_plug",
            "duel:79640:gag_pulse", "duel:79641:milker_pulse", "duel:79642:clit_sucker_pulse", "duel:79643:vibrator_pulse", "duel:79644:anal_plug_pulse",
            "duel:79640:break_duelist"
        };
        foreach (string exp in expected)
            Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, exp, out _),
                $"Expected {exp}; got: {string.Join(", ", hits.Select(h => h.Id))}");
    }

    [Test]
    public void Lua_SealedToys_79642_Discard_79643_Negate_79644_NegateAttack()
    {
        // Put 79642, 79643, 79644 + 39607 (SealedToy Effect Monster) on P1's field.
        // P0 Normal Summons 36326160 (triggers monster effect -> P1 chains 79643 negate),
        // enters Battle and attacks with 36326160 (-> P1 activates 79644 negate_attack),
        // then ends turn with a card in hand (-> P1's 79642 discard triggers in P0's End Phase).
        string lua = WrapLua(
            "Debug.AddCard(36326160,0,0,LOCATION_HAND,0,POS_FACEDOWN)\n" +
            "Debug.AddCard(79840,0,0,LOCATION_HAND,1,POS_FACEDOWN)\n" +
            "Debug.AddCard(73810864,0,0,LOCATION_DECK,0,POS_FACEDOWN)\n" +
            "Debug.AddCard(39607,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)\n" +
            "Debug.AddCard(79642,1,1,LOCATION_SZONE,0,POS_FACEUP)\n" +
            "Debug.AddCard(79643,1,1,LOCATION_SZONE,1,POS_FACEUP)\n" +
            "Debug.AddCard(79644,1,1,LOCATION_SZONE,2,POS_FACEUP)");
        bool summoned = false, enteredBattle = false, attacked = false, endedTurn = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (p.Player != 0) return null;
                if (!summoned && p.Summonable.Count > 0) { summoned = true; return p.Summon(0); }
                if (!enteredBattle && p.CanBattlePhase) { enteredBattle = true; return p.BattlePhase(); }
                if (!endedTurn) { endedTurn = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!attacked && p.Attackers.Count > 0) { attacked = true; return p.Attack(0); }
                return p.EndPhase();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79643:negate", out _),
            $"Expected duel:79643:negate; got: {string.Join(", ", hits.Select(h => h.Id))}");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79644:negate_attack", out _),
            $"Expected duel:79644:negate_attack; got: {string.Join(", ", hits.Select(h => h.Id))}");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:79642:discard", out _),
            $"Expected duel:79642:discard; got: {string.Join(", ", hits.Select(h => h.Id))}");
    }
}
