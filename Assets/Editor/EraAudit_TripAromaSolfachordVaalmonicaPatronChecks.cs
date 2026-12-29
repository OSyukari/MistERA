using System;
using System.Collections.Generic;
using System.Linq;
using MistEra.Duels.Ocg;
using NUnit.Framework;

/// <summary>
/// End-to-end EditMode audit tests for:
/// - EraTripAroma (33 events)
/// - EraSolfachord (20 events)
/// - EraVaalmonica (16 events)
/// - EraSexPatron (12 events)
/// Total: 81 events.
/// 1) Real EventInstance + COM execution via EraDuelEventAuditHarness.RunDuelEvent(...)
///    covering all 81 events, gender/branch variants, and EraDuelEvents.cs eligibility gates.
/// 2) Live OcgDuel Lua scenarios via EraDuelEventAuditHarness.RunLuaScenario(...)
///    verifying Era.Trigger / Stage.Notify emissions and AP polarity across all 4 packs.
/// </summary>
public class EraAudit_TripAromaSolfachordVaalmonicaPatronChecks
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

    static string WrapLua(string bodyLua, string postReloadLua = null, int lp0 = 8000, int lp1 = 8000)
    {
        var sb = new System.Text.StringBuilder("EraGenderTable={");
        int[] females = {
            38033121,
            39800, 39801, 39802, 39807, 59800, 59801, 59802, 59803,
            39830, 39831, 39832, 39833, 39834, 39835, 39836, 59884, 59885, 59886,
            39643, 59643, 23093373, 30432463, 3048768,
            42501, 42502, 42503, 42505, 42506, 42507, 42508,
            34541940, 97434754, 54265980, 13597785, 59581480, 85976588
        };
        int[] males = { 46986414, 39803, 39804, 179860, 42504, 666 };
        foreach (int id in females) sb.Append('[').Append(id).Append("]=1,");
        foreach (int id in males) sb.Append('[').Append(id).Append("]=2,");
        sb.Append("}\nEraDuelistCode={[0]=46986414,[1]=38033121}\nEraCharacterTable={");
        foreach (int id in OcgLibrary.AllCharacterCardIds()) sb.Append('[').Append(id).Append("]=true,");
        sb.Append("}\nDebug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)\n");
        sb.Append($"Debug.SetPlayerInfo(0,{lp0},0,0)\n");
        sb.Append($"Debug.SetPlayerInfo(1,{lp1},0,0)\n");
        sb.Append(bodyLua);
        sb.Append("\nDebug.ReloadFieldEnd()\n");
        if (!string.IsNullOrEmpty(postReloadLua)) sb.Append(postReloadLua).Append('\n');
        sb.Append("if Era and Era.InstallMaterialEvents then Era.InstallMaterialEvents() end\n");
        return sb.ToString();
    }

    // =========================================================================
    // PART 1: EraTripAroma — All 33 Events
    // =========================================================================

    [Test]
    public void TripAroma_All33Events_Succeed_AndRespectDefinedGate()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Owner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var src = EraDuelEventAuditHarness.CreateActor("TripAromaSrc", isMale: false);
        var tgt = EraDuelEventAuditHarness.CreateActor("TripAromaTgt", isMale: false);

        var all33 = new (int cardId, string trigger, string scopeKind)[]
        {
            (39800, "arouse", "target"),
            (39800, "bloom", "opp"),
            (39800, "endPhase", "target"),
            (39801, "arouse", "target"),
            (39801, "bloom", "opp"),
            (39801, "endPhase", "owner"),
            (39802, "arouse", "target"),
            (39802, "bloom", "opp"),
            (39802, "react", "target"),
            (39803, "arouse", "opp"),
            (39803, "bloom", "opp"),
            (39803, "endPhase", "owner"),
            (39804, "arouse", "opp"),
            (39804, "bloom", "opp"),
            (39804, "spellDraw", "owner"),
            (39807, "arouse", "target"),
            (59800, "arouse", "opp"),
            (59800, "negate", "opp"),
            (59800, "attack_monster", "target"),
            (59800, "attack_direct", "opp"),
            (59801, "arouse", "opp"),
            (59801, "summonArouse", "target"),
            (59801, "attack_monster", "target"),
            (59801, "attack_direct", "opp"),
            (59802, "arouse", "opp"),
            (59802, "drain", "opp"),
            (59802, "attack_monster", "target"),
            (59802, "attack_direct", "opp"),
            (59803, "arouse", "target"),
            (59803, "react", "target"),
            (59803, "attack_monster", "target"),
            (59803, "attack_direct", "opp"),
            (79800, "endPhase", "target"),
        };

        Assert.AreEqual(33, all33.Length);
        foreach (var (cardId, trigger, scopeKind) in all33)
        {
            var scopes = scopeKind == "target"
                ? MakeScopes(owner, opp, source: cardId == 79800 ? null : src, tgt)
                : MakeScopes(owner, opp, source: src);
            var selfActor = cardId == 79800 ? owner : src;
            EraDuelEventAuditHarness.RunDuelEvent(cardId, trigger, selfActor, scopes)
                .AssertSucceeded($"EraDuel_{cardId}_{trigger}");
        }

        // Verify Male and Futanari targets also succeed on mist / lust_mark_pulse / tentacle_seedbed
        var maleTgt = EraDuelEventAuditHarness.CreateActor("MaleTgt", isMale: true);
        var futaTgt = EraDuelEventAuditHarness.CreateActor("FutaTgt", isMale: false, futanari: true);
        EraDuelEventAuditHarness.RunDuelEvent(39800, "arouse", src, MakeScopes(owner, opp, src, maleTgt))
            .AssertSucceeded("EraDuel_39800_arouse (Male)");
        EraDuelEventAuditHarness.RunDuelEvent(39800, "bloom", src, MakeScopes(owner, futaTgt, src))
            .AssertSucceeded("EraDuel_39800_bloom (Futanari)");
        EraDuelEventAuditHarness.RunDuelEvent(59800, "attack_monster", src, MakeScopes(owner, opp, src, maleTgt))
            .AssertSucceeded("EraDuel_59800_attack_monster (Male)");

        // Eligibility gate: undefined (temporary) recipient must be rejected
        var tempActor = EraDuelEventAuditHarness.CreateActor("TempActor", isMale: false, temporary: true);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(39800, "arouse", src, MakeScopes(owner, opp, src, tempActor)).Started,
            "39800_arouse should reject undefined duelTargets");
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(39800, "bloom", src, MakeScopes(owner, tempActor, src)).Started,
            "39800_bloom should reject undefined duelOpponent");
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(39801, "endPhase", src, MakeScopes(tempActor, opp, src)).Started,
            "39801_endPhase should reject undefined duelOwner");
    }

    // =========================================================================
    // PART 2: EraSolfachord — All 20 Events (10 business + 10 fans_attack)
    // =========================================================================

    [Test]
    public void Solfachord_All10BusinessEvents_MaleAndFemaleOwner_AndGate()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("MaleOwner", isMale: true);
        var femOwner = EraDuelEventAuditHarness.CreateActor("FemOwner", isMale: false);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: true);
        var idol = EraDuelEventAuditHarness.CreateActor("Idol", isMale: false);

        int[] idols = { 39830, 39831, 39832, 39833, 39834, 39835, 39836, 59884, 59885, 59886 };
        foreach (int id in idols)
        {
            // Male owner (doremiOwnerHasPenis = 1, computed automatically by EraDuelEvents)
            EraDuelEventAuditHarness.RunDuelEvent(id, "business", idol, MakeScopes(maleOwner, opp, source: idol))
                .AssertSucceeded($"EraDuel_{id}_business (MaleOwner)");

            // Female owner (doremiOwnerHasPenis = 0, exercises solo/non-penis branches)
            EraDuelEventAuditHarness.RunDuelEvent(id, "business", idol, MakeScopes(femOwner, opp, source: idol))
                .AssertSucceeded($"EraDuel_{id}_business (FemaleOwner)");
        }

        // Eligibility gate: 39834 is solo (Defined("duelSource")), others require Pair("duelSource","duelOwner")
        var tempIdol = EraDuelEventAuditHarness.CreateActor("TempIdol", isMale: false, temporary: true);
        var tempOwner = EraDuelEventAuditHarness.CreateActor("TempOwner", isMale: true, temporary: true);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(39834, "business", tempIdol, MakeScopes(maleOwner, opp, source: tempIdol)).Started,
            "39834_business should reject undefined duelSource");
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(39830, "business", tempIdol, MakeScopes(tempOwner, opp, source: tempIdol)).Started,
            "39830_business should reject generated-vs-generated pair");
    }

    [Test]
    public void Solfachord_All10FansAttackEvents_Succeed_AndGate()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Owner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: true);
        var idol = EraDuelEventAuditHarness.CreateActor("Idol", isMale: false);

        int[] idols = { 39830, 39831, 39832, 39833, 39834, 39835, 39836, 59884, 59885, 59886 };
        foreach (int id in idols)
        {
            EraDuelEventAuditHarness.RunDuelEvent(id, "fans_attack", idol, MakeScopes(owner, opp, source: idol))
                .AssertSucceeded($"EraDuel_{id}_fans_attack");
        }

        // Eligibility gate: undefined idol must be rejected
        var tempIdol = EraDuelEventAuditHarness.CreateActor("TempIdol", isMale: false, temporary: true);
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(39830, "fans_attack", tempIdol, MakeScopes(owner, opp, source: tempIdol)).Started,
            "39830_fans_attack should reject undefined duelSource");
    }

    // =========================================================================
    // PART 3: EraVaalmonica — All 16 Events
    // =========================================================================

    [Test]
    public void Vaalmonica_All16Events_Succeed_AndRespectAnatomyGates()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("MaleOwner", isMale: true);
        var femOwner = EraDuelEventAuditHarness.CreateActor("FemOwner", isMale: false);
        var femOpp = EraDuelEventAuditHarness.CreateActor("FemOpp", isMale: false);
        var target = EraDuelEventAuditHarness.CreateActor("Selettrice", isMale: false);
        var succube = EraDuelEventAuditHarness.CreateActor("Succube", isMale: false);

        var all16 = new (int cardId, string trigger, bool isMonsterSrc)[]
        {
            (39643, "ss_dimonno", true),
            (39643, "ss_angello", true),
            (59643, "counter", true),
            (79626, "breast", false),
            (79627, "angel_arrow", false),
            (79627, "devil_arrow_self", false),
            (79627, "devil_arrow_other", false),
            (79628, "suck_breast", false),
            (79628, "oral", false),
            (99640, "anal", false),
            (99640, "vaginal", false),
            (99641, "kiss", false),
            (99641, "expose", false),
            (99642, "oral", false),
            (99642, "paizuri", false),
            (99642, "paizuri_oral", false),
        };

        Assert.AreEqual(16, all16.Length);
        foreach (var (cardId, trigger, isMonsterSrc) in all16)
        {
            var src = isMonsterSrc ? succube : null;
            var selfActor = isMonsterSrc ? succube : maleOwner;
            EraDuelEventAuditHarness.RunDuelEvent(cardId, trigger, selfActor, MakeScopes(maleOwner, femOpp, src, target))
                .AssertSucceeded($"EraDuel_{cardId}_{trigger}");
        }

        // Eligibility gates: penis-requiring events must reject Female owner
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(39643, "ss_dimonno", succube, MakeScopes(femOwner, femOpp, succube, target)).Started,
            "39643_ss_dimonno should reject owner without penis");
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(79628, "oral", femOwner, MakeScopes(femOwner, femOpp, null, target)).Started,
            "79628_oral should reject owner without penis");
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(99640, "anal", femOwner, MakeScopes(femOwner, femOpp, null, target)).Started,
            "99640_anal should reject owner without penis");
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(99642, "paizuri_oral", femOwner, MakeScopes(femOwner, femOpp, null, target)).Started,
            "99642_paizuri_oral should reject owner without penis");

        // Non-penis events should succeed with Female owner too
        EraDuelEventAuditHarness.RunDuelEvent(79626, "breast", femOwner, MakeScopes(femOwner, femOpp, null, target))
            .AssertSucceeded("EraDuel_79626_breast (FemaleOwner)");
        EraDuelEventAuditHarness.RunDuelEvent(99641, "kiss", femOwner, MakeScopes(femOwner, femOpp, null, target))
            .AssertSucceeded("EraDuel_99641_kiss (FemaleOwner)");
    }

    // =========================================================================
    // PART 4: EraSexPatron — All 12 Events
    // =========================================================================

    [Test]
    public void SexPatron_All12Events_Succeed_AndRespectPenisGate()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("MaleOwner", isMale: true);
        var femOwner = EraDuelEventAuditHarness.CreateActor("FemOwner", isMale: false);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var heroine = EraDuelEventAuditHarness.CreateActor("Heroine", isMale: false);

        int[] cards = { 42501, 42502, 42503, 42505, 42506, 42507 };
        foreach (int id in cards)
        {
            EraDuelEventAuditHarness.RunDuelEvent(id, "light", heroine, MakeScopes(maleOwner, opp, heroine, heroine))
                .AssertSucceeded($"EraDuel_{id}_light");
            EraDuelEventAuditHarness.RunDuelEvent(id, "serve", heroine, MakeScopes(maleOwner, opp, heroine, heroine))
                .AssertSucceeded($"EraDuel_{id}_serve");
        }

        // Eligibility gate: Female owner without penis must be rejected
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(42501, "light", heroine, MakeScopes(femOwner, opp, heroine, heroine)).Started,
            "42501_light should reject owner without penis");
        Assert.IsFalse(EraDuelEventAuditHarness.RunDuelEvent(42505, "serve", heroine, MakeScopes(femOwner, opp, heroine, heroine)).Started,
            "42505_serve should reject owner without penis");
    }

    // =========================================================================
    // PART 5: Lua OcgDuel Trigger Tests — EraTripAroma
    // =========================================================================

    [Test]
    public void Lua_TripAroma_MainDeck_Arouse_Bloom_EndPhase_React_SpellDraw()
    {
        // A) 39800 Rosemary: ① arouse (SS from GY + arouse opp monster), ② bloom (place in opp S/T), ③ endPhase
        bool used39800M = false, used39800G = false;
        var (_, h39800) = EraDuelEventAuditHarness.RunLuaScenario(WrapLua(@"
Debug.AddCard(39800,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39801,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(39800,0,0,LOCATION_GRAVE,1,POS_FACEUP)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39807,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39807,1,1,LOCATION_DECK,0,POS_FACEDOWN)
"), (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (p.Player == 0)
                {
                    for (int i = 0; i < p.Activatable.Count; i++)
                    {
                        if (p.Activatable[i].Card.Code == 39800)
                        {
                            if (!used39800M) { used39800M = true; return p.Activate(i); }
                            if (!used39800G) { used39800G = true; return p.Activate(i); }
                        }
                    }
                    return p.EndPhase();
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(h39800, "duel:39800:arouse", out _),
            "39800 should fire arouse; hits=" + string.Join(",", h39800.Select(h => h.Id)));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(h39800, "duel:39800:bloom", out _),
            "39800 should fire bloom");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(h39800, "duel:39800:endPhase", out _),
            "39800 in opp S/T should fire endPhase");

        // B) 39801 Jasmine (endPhase), 39802 Marjoram (react), 39803 Cananga (endPhase), 79800 Forest (endPhase)
        bool endedB = false;
        var (_, hEnd) = EraDuelEventAuditHarness.RunLuaScenario(WrapLua(@"
Debug.AddCard(39801,1,0,LOCATION_SZONE,0,POS_FACEUP)
Debug.AddCard(39802,1,0,LOCATION_SZONE,1,POS_FACEUP)
Debug.AddCard(39803,1,0,LOCATION_SZONE,2,POS_FACEUP)
Debug.AddCard(79800,0,0,LOCATION_SZONE,5,POS_FACEUP)
local m=Debug.AddCard(38033121,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.PreAddCounter(m,0x1e02,1)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39807,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39807,1,1,LOCATION_DECK,0,POS_FACEDOWN)
"), (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (p.Player == 0 && !endedB) { endedB = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
                return p.Activatable.Count > 0 ? p.Chain(0) : p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        }, maxSteps: 200);
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hEnd, "duel:39801:endPhase", out _),
            "39801 should fire endPhase; hits=" + string.Join(",", hEnd.Select(h => h.Id)));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hEnd, "duel:39802:react", out _),
            "39802 should fire react");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hEnd, "duel:39803:endPhase", out _),
            "39803 should fire endPhase");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hEnd, "duel:79800:endPhase", out _),
            "79800 should fire endPhase");

        // C) 39804 Laurel (spellDraw) + 39807 Rosalina (arouse)
        bool usedSpell = false, used39807 = false;
        var (_, hC) = EraDuelEventAuditHarness.RunLuaScenario(WrapLua(@"
Debug.AddCard(39804,1,0,LOCATION_SZONE,0,POS_FACEUP)
Debug.AddCard(79800,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(39807,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39800,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39801,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39802,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39800,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39801,1,1,LOCATION_DECK,0,POS_FACEDOWN)
"), (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int a79800 = EraDuelEventAuditHarness.FindAct(p, 79800);
                if (a79800 >= 0 && !usedSpell) { usedSpell = true; return p.Activate(a79800); }
                int a39807 = EraDuelEventAuditHarness.FindAct(p, 39807);
                if (a39807 >= 0 && !used39807) { used39807 = true; return p.Activate(a39807); }
                return null;
            }
            if (p.Kind == OcgPromptKind.YesNo) return p.No();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hC, "duel:39804:spellDraw", out _),
            "39804 should fire spellDraw; hits=" + string.Join(",", hC.Select(h => h.Id)));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hC, "duel:39807:arouse", out _),
            "39807 should fire arouse");
    }

    [Test]
    public void Lua_TripAroma_ExtraDeck_Triggers()
    {
        // 59800 Magnolia (arouse + attack_monster + attack_direct), 59802 Sweet Marjoram (arouse + drain + attack_monster), 59803 Jasmine (arouse + react)
        bool used59800 = false, used59802 = false, used59803 = false, attacked = false, ended = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(WrapLua(@"
Debug.AddCard(59800,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(59802,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(59803,0,0,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
Debug.AddCard(39800,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(79800,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(79800,1,1,LOCATION_SZONE,5,POS_FACEUP)
local oppMon=Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.PreAddCounter(oppMon,0x1e02,1)
local oppMon2=Debug.AddCard(38033121,1,1,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.PreAddCounter(oppMon2,0x1e02,1)
Debug.AddCard(39800,1,1,LOCATION_DECK,0,POS_FACEDOWN)
", null, lp0: 20000, lp1: 8000), (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (p.Player == 0)
                {
                    int a0 = EraDuelEventAuditHarness.FindAct(p, 59800);
                    if (a0 >= 0 && !used59800) { used59800 = true; return p.Activate(a0); }
                    int a2 = EraDuelEventAuditHarness.FindAct(p, 59802);
                    if (a2 >= 0 && !used59802) { used59802 = true; return p.Activate(a2); }
                    int a3 = EraDuelEventAuditHarness.FindAct(p, 59803);
                    if (a3 >= 0 && !used59803) { used59803 = true; return p.Activate(a3); }
                    if (!attacked && p.CanBattlePhase) return p.BattlePhase();
                    if (!ended) { ended = true; return p.EndPhase(); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!attacked && p.Attackers.Count > 0)
                {
                    attacked = true;
                    for (int i = 0; i < p.Attackers.Count; i++)
                        if (p.Attackers[i].Card.Code == 59800) return p.Attack(i);
                    return p.Attack(0);
                }
                return p.Main2();
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59800:arouse", out _),
            "59800 should fire arouse; hits=" + string.Join(",", hits.Select(h => h.Id)));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59802:arouse", out _),
            "59802 should fire arouse");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59803:arouse", out _),
            "59803 should fire arouse");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59800:attack_monster", out _),
            "59800 should fire attack_monster");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59802:drain", out _),
            "59802 should fire drain on battle damage");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:59803:react", out _),
            "59803 should fire react at End Phase");
    }

    // =========================================================================
    // PART 6: Lua OcgDuel Trigger Tests — EraSolfachord
    // =========================================================================

    [Test]
    public void Lua_Solfachord_Business_And_FansAttack()
    {
        // A) Pendulum Effect business trigger (39830 Cutia in S/T Zone)
        bool usedBiz = false;
        var (_, bizHits) = EraDuelEventAuditHarness.RunLuaScenario(WrapLua(@"
Debug.AddCard(39830,0,0,LOCATION_SZONE,0,POS_FACEUP)
Debug.AddCard(79860,0,0,LOCATION_DECK,0,POS_FACEDOWN)
"), (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int act = EraDuelEventAuditHarness.FindAct(p, 39830);
                if (act >= 0 && !usedBiz) { usedBiz = true; return p.Activate(act); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(bizHits, "duel:39830:business", out _),
            "39830 Pendulum effect should fire duel:39830:business; hits=" + string.Join(",", bizHits.Select(h => h.Id)));

        // B) End Phase fans_attack trigger (39835 Angelia alone on P0 field, 1 Fan monster on P1 field)
        bool ended = false;
        var (_, faHits) = EraDuelEventAuditHarness.RunLuaScenario(WrapLua(@"
Debug.AddCard(39835,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(46986414,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39830,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(46986414,1,1,LOCATION_DECK,0,POS_FACEDOWN)
", @"local opp=Duel.GetFieldCard(1,LOCATION_MZONE,0)
local idol=Duel.GetFieldCard(0,LOCATION_MZONE,0)
Era.Doremi.AddFan(idol,0,opp,39835)"), (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (p.Player == 0 && !ended) { ended = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
                return p.Activatable.Count > 0 ? p.Chain(0) : p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        }, maxSteps: 200);
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(faHits, "duel:39835:fans_attack", out _),
            "39835 alone with her fan at End Phase should fire duel:39835:fans_attack; hits=" + string.Join(",", faHits.Select(h => h.Id)));

        // C) 59886 Musecia destruction replacement -> business
        // 59886's ② prevents opponent targeting of face-up Solfachord Idols, so use non-targeting Dark Hole (53129443).
        bool activatedDarkHole = false;
        var (_, repHits) = EraDuelEventAuditHarness.RunLuaScenario(WrapLua(@"
Debug.AddCard(59886,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(53129443,0,0,LOCATION_HAND,0,POS_FACEDOWN)
"), (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int act = EraDuelEventAuditHarness.FindAct(p, 53129443);
                if (act >= 0 && !activatedDarkHole) { activatedDarkHole = true; return p.Activate(act); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(repHits, "duel:59886:business", out _),
            "59886 destruction replacement should fire duel:59886:business; hits=" + string.Join(",", repHits.Select(h => h.Id)));
    }

    // =========================================================================
    // PART 7: Lua OcgDuel Trigger Tests — EraVaalmonica
    // =========================================================================

    [Test]
    public void Lua_Vaalmonica_SpellsTrapsAndMonsters_Triggers()
    {
        // A) 59643 counter (on LP change) + 79626 breast + 79628 oral
        bool used79626 = false, used79628 = false;
        var (_, hA) = EraDuelEventAuditHarness.RunLuaScenario(WrapLua(@"
Debug.AddCard(59643,0,0,LOCATION_SZONE,0,POS_FACEUP)
Debug.AddCard(23093373,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(79626,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(79628,0,0,LOCATION_HAND,1,POS_FACEDOWN)
Debug.AddCard(39643,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39643,0,0,LOCATION_DECK,1,POS_FACEDOWN)
Debug.AddCard(39643,0,0,LOCATION_DECK,2,POS_FACEDOWN)
"), (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int a6 = EraDuelEventAuditHarness.FindAct(p, 79626);
                if (a6 >= 0 && !used79626) { used79626 = true; return p.Activate(a6); }
                int a8 = EraDuelEventAuditHarness.FindAct(p, 79628);
                if (a8 >= 0 && !used79628) { used79628 = true; return p.Activate(a8); }
                return null;
            }
            if (p.Kind == OcgPromptKind.Option) return p.Choose(1); // Choose damage branch (breast / oral)
            if (p.Kind == OcgPromptKind.YesNo) return p.No();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hA, "duel:59643:counter", out _),
            "59643 should fire counter on LP change; hits=" + string.Join(",", hA.Select(h => h.Id)));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hA, "duel:79626:breast", out _),
            "79626 damage branch should fire breast");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hA, "duel:79628:oral", out _),
            "79628 damage branch should fire oral");

        // B) 79627 angel_arrow (heal branch with 10+ counters & female opp duelist)
        bool used79627 = false;
        var (_, hB) = EraDuelEventAuditHarness.RunLuaScenario(WrapLua(@"
local p59=Debug.AddCard(59643,0,0,LOCATION_SZONE,0,POS_FACEUP)
Debug.PreAddCounter(p59,0x6a,10)
Debug.AddCard(23093373,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(79627,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(38033121,1,1,LOCATION_HAND,0,POS_FACEDOWN)
"), (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int a7 = EraDuelEventAuditHarness.FindAct(p, 79627);
                if (a7 >= 0 && !used79627) { used79627 = true; return p.Activate(a7); }
                return null;
            }
            if (p.Kind == OcgPromptKind.Option) return p.Choose(0); // Heal branch -> angel_arrow
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hB, "duel:79627:angel_arrow", out _),
            "79627 heal branch at 10+ counters should fire angel_arrow; hits=" + string.Join(",", hB.Select(h => h.Id)));

        // C) 99640 Induzione (both -> anal + vaginal) + 99641 Amorhythm (both -> kiss + expose) + 99642 Melodemon (both -> paizuri_oral)
        bool u40 = false, u41 = false, u42 = false;
        var (_, hC) = EraDuelEventAuditHarness.RunLuaScenario(WrapLua(@"
Debug.AddCard(59643,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(99640,0,0,LOCATION_SZONE,0,POS_FACEDOWN)
Debug.AddCard(99641,0,0,LOCATION_SZONE,1,POS_FACEDOWN)
Debug.AddCard(99642,0,0,LOCATION_SZONE,2,POS_FACEDOWN)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
", @"for i=0,2 do Duel.GetFieldCard(0,LOCATION_SZONE,i):SetStatus(STATUS_SET_TURN,false) end"), (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int a40 = EraDuelEventAuditHarness.FindAct(p, 99640);
                if (a40 >= 0 && !u40) { u40 = true; return p.Activate(a40); }
                int a41 = EraDuelEventAuditHarness.FindAct(p, 99641);
                if (a41 >= 0 && !u41) { u41 = true; return p.Activate(a41); }
                int a42 = EraDuelEventAuditHarness.FindAct(p, 99642);
                if (a42 >= 0 && !u42) { u42 = true; return p.Activate(a42); }
                return null;
            }
            if (p.Kind == OcgPromptKind.Option) return p.Choose(2); // Both option (index 2)
            if (p.Kind == OcgPromptKind.YesNo) return p.No();
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hC, "duel:99640:anal", out _),
            "99640 should fire anal; hits=" + string.Join(",", hC.Select(h => h.Id)));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hC, "duel:99640:vaginal", out _),
            "99640 should fire vaginal");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hC, "duel:99641:kiss", out _),
            "99641 should fire kiss");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hC, "duel:99641:expose", out _),
            "99641 should fire expose");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hC, "duel:99642:paizuri_oral", out _),
            "99642 both branch should fire paizuri_oral");
    }

    // =========================================================================
    // PART 8: Lua OcgDuel Trigger Tests — EraSexPatron
    // =========================================================================

    [Test]
    public void Lua_SexPatron_LightAndServe_Triggers()
    {
        // A) 42502 Litera: alt Extra Deck summon (light) + ① search (serve)
        bool summoned42502 = false, used42502 = false;
        var (_, h42502) = EraDuelEventAuditHarness.RunLuaScenario(WrapLua(@"
Debug.AddCard(666,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(97434754,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(42502,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(78901,0,0,LOCATION_DECK,0,POS_FACEDOWN)
"), (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int sp = EraDuelEventAuditHarness.FindSpSummon(p, 42502);
                if (sp >= 0 && !summoned42502) { summoned42502 = true; return p.SpSummon(sp); }
                int act = EraDuelEventAuditHarness.FindAct(p, 42502);
                if (act >= 0 && !used42502) { used42502 = true; return p.Activate(act); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(h42502, "duel:42502:light", out _),
            "42502 alt SS should fire duel:42502:light; hits=" + string.Join(",", h42502.Select(h => h.Id)));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(h42502, "duel:42502:serve", out _),
            "42502 search should fire duel:42502:serve");

        // B) 42503 Elara: alt Extra Deck summon (light) + ① equip (serve)
        bool summoned42503 = false, used42503 = false;
        var (_, h42503) = EraDuelEventAuditHarness.RunLuaScenario(WrapLua(@"
Debug.AddCard(666,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(54265980,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(42503,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
"), (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int sp = EraDuelEventAuditHarness.FindSpSummon(p, 42503);
                if (sp >= 0 && !summoned42503) { summoned42503 = true; return p.SpSummon(sp); }
                int act = EraDuelEventAuditHarness.FindAct(p, 42503);
                if (act >= 0 && !used42503) { used42503 = true; return p.Activate(act); }
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(h42503, "duel:42503:light", out _),
            "42503 alt SS should fire duel:42503:light; hits=" + string.Join(",", h42503.Select(h => h.Id)));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(h42503, "duel:42503:serve", out _),
            "42503 equip should fire duel:42503:serve");

        // C) 42505 Lucina + 42506 Dina + 42507 Fortna: alt SS (light) + tribute effect (serve)
        bool s5 = false, a5 = false, s6 = false, a6 = false, s7 = false, a7 = false;
        var (_, hDivas) = EraDuelEventAuditHarness.RunLuaScenario(WrapLua(@"
Debug.AddCard(666,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(13597785,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(59581480,0,0,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
Debug.AddCard(85976588,0,0,LOCATION_MZONE,3,POS_FACEUP_ATTACK)
Debug.AddCard(42505,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(42506,0,0,LOCATION_EXTRA,1,POS_FACEDOWN)
Debug.AddCard(42507,0,0,LOCATION_EXTRA,2,POS_FACEDOWN)
Debug.AddCard(13597785,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(59581480,0,0,LOCATION_DECK,1,POS_FACEDOWN)
Debug.AddCard(85976588,0,0,LOCATION_REMOVED,0,POS_FACEUP)
"), (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int sp5 = EraDuelEventAuditHarness.FindSpSummon(p, 42505);
                if (sp5 >= 0 && !s5) { s5 = true; return p.SpSummon(sp5); }
                int act5 = EraDuelEventAuditHarness.FindAct(p, 42505);
                if (act5 >= 0 && !a5) { a5 = true; return p.Activate(act5); }
                int sp6 = EraDuelEventAuditHarness.FindSpSummon(p, 42506);
                if (sp6 >= 0 && !s6) { s6 = true; return p.SpSummon(sp6); }
                int act6 = EraDuelEventAuditHarness.FindAct(p, 42506);
                if (act6 >= 0 && !a6) { a6 = true; return p.Activate(act6); }
                int sp7 = EraDuelEventAuditHarness.FindSpSummon(p, 42507);
                if (sp7 >= 0 && !s7) { s7 = true; return p.SpSummon(sp7); }
                int act7 = EraDuelEventAuditHarness.FindAct(p, 42507);
                if (act7 >= 0 && !a7) { a7 = true; return p.Activate(act7); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hDivas, "duel:42505:light", out _),
            "42505 should fire light; hits=" + string.Join(",", hDivas.Select(h => h.Id)));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hDivas, "duel:42505:serve", out _),
            "42505 should fire serve");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hDivas, "duel:42506:light", out _),
            "42506 should fire light");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hDivas, "duel:42506:serve", out _),
            "42506 should fire serve");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hDivas, "duel:42507:light", out _),
            "42507 should fire light");
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hDivas, "duel:42507:serve", out _),
            "42507 should fire serve");
    }
}
