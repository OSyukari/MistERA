using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using MistEra.Duels.Ocg;
using NUnit.Framework;

/// <summary>
/// End-to-end EditMode audit tests for EraTraptrix (21 events) and EraWakuranma (74 events):
/// 1) Real EventInstance + COM execution via EraDuelEventAuditHarness.RunDuelEvent(...)
///    covering all 21 EraTraptrix events and all 74 EraWakuranma events (including counter/gender
///    branches and fallback options).
/// 2) Live OcgDuel Lua scenarios via EraDuelEventAuditHarness.RunLuaScenario(...)
///    verifying Era.Trigger / Stage.Notify emission and COM polarity for both packs.
/// </summary>
public class EraAudit_WakuranmaTraptrixChecks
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

    static Dictionary<string, List<string>> WithCounters(int counters)
    {
        return new Dictionary<string, List<string>>
        {
            ["duelCounters"] = new List<string> { counters.ToString() }
        };
    }

    static string WrapLua(string bodyLua, string postReloadLua = null)
    {
        var sb = new StringBuilder("EraGenderTable={");
        int[] females = {
            14558127,
            39570, 39571, 39572, 39573, 39574, 59810, 59811, 59812, 59813, 99821,
            40070, 40071, 40072, 40073, 40074, 40075, 40076, 40077, 40079, 40080, 40081, 40083, 40084, 99073
        };
        foreach (int id in females) sb.Append('[').Append(id).Append("]=1,");
        sb.Append("[46986414]=2,[40078]=3,");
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
    // PART 1: EraTraptrix — All 21 Events
    // =========================================================================

    [Test]
    public void Traptrix_59810_SpSummon_Succeeds()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Owner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var sera = EraDuelEventAuditHarness.CreateActor("Sera", isMale: false);

        var r = EraDuelEventAuditHarness.RunDuelEvent(59810, "spsummon", sera, MakeScopes(owner, opp, source: sera));
        r.AssertSucceeded("EraDuel_59810_spsummon");
    }

    [Test]
    public void Traptrix_HoleMilk_All9Cards_MaleAndFemaleOwner_Succeed()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("MaleOwner", isMale: true);
        var femaleOwner = EraDuelEventAuditHarness.CreateActor("FemaleOwner", isMale: false);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var traptrix = EraDuelEventAuditHarness.CreateActor("Traptrix", isMale: false);

        int[] cards = { 39570, 39571, 39572, 39573, 39574, 59810, 59811, 59812, 59813 };
        foreach (int cardId in cards)
        {
            var rMale = EraDuelEventAuditHarness.RunDuelEvent(cardId, "hole_milk", traptrix, MakeScopes(maleOwner, opp, source: traptrix));
            rMale.AssertSucceeded($"EraDuel_{cardId}_hole_milk (male owner -> cowgirl)");

            var rFemale = EraDuelEventAuditHarness.RunDuelEvent(cardId, "hole_milk", traptrix, MakeScopes(femaleOwner, opp, source: traptrix));
            rFemale.AssertSucceeded($"EraDuel_{cardId}_hole_milk (female owner -> kiss fallback)");
        }
    }

    [Test]
    public void Traptrix_Predation_All9Cards_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Owner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var traptrix = EraDuelEventAuditHarness.CreateActor("Traptrix", isMale: false);
        var victim = EraDuelEventAuditHarness.CreateActor("Victim", isMale: false);

        int[] cards = { 39570, 39571, 39572, 39573, 39574, 59810, 59811, 59812, 59813 };
        foreach (int cardId in cards)
        {
            var r = EraDuelEventAuditHarness.RunDuelEvent(cardId, "predation", traptrix, MakeScopes(owner, opp, source: traptrix, victim));
            r.AssertSucceeded($"EraDuel_{cardId}_predation");
        }
    }

    [Test]
    public void Traptrix_59812_PredatePlayer_And_99823_SqueezeHoney_Succeed()
    {
        var maleOwner = EraDuelEventAuditHarness.CreateActor("MaleOwner", isMale: true);
        var femaleOwner = EraDuelEventAuditHarness.CreateActor("FemaleOwner", isMale: false);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var traptrix = EraDuelEventAuditHarness.CreateActor("Traptrix", isMale: false);

        var r1 = EraDuelEventAuditHarness.RunDuelEvent(59812, "predate_player", opp, MakeScopes(maleOwner, opp, source: traptrix));
        r1.AssertSucceeded("EraDuel_59812_predate_player");

        var r2Male = EraDuelEventAuditHarness.RunDuelEvent(99823, "squeeze_honey", traptrix, MakeScopes(maleOwner, opp, source: traptrix, traptrix));
        r2Male.AssertSucceeded("EraDuel_99823_squeeze_honey (male owner -> cowgirl)");

        var r2Female = EraDuelEventAuditHarness.RunDuelEvent(99823, "squeeze_honey", traptrix, MakeScopes(femaleOwner, opp, source: traptrix, traptrix));
        r2Female.AssertSucceeded("EraDuel_99823_squeeze_honey (female owner -> kiss fallback)");
    }

    // =========================================================================
    // PART 2: EraWakuranma — All 74 Events
    // =========================================================================

    [Test]
    public void Wakuranma_Conquered_All9Cards_BothCounterBranches_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Owner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: true);
        var attacker = EraDuelEventAuditHarness.CreateActor("MaleAttacker", isMale: true);
        var wak = EraDuelEventAuditHarness.CreateActor("Wakuranma", isMale: false);

        int[] cards = { 40070, 40071, 40072, 40073, 40074, 40076, 40081, 40083, 40084 };
        foreach (int cardId in cards)
        {
            foreach (int eq in new[] { 0, 1 })
            {
                var r = EraDuelEventAuditHarness.RunDuelEvent(
                    cardId, "conquered", attacker,
                    MakeScopes(owner, opp, source: attacker, wak),
                    WithCounters(eq));
                r.AssertSucceeded($"EraDuel_{cardId}_conquered (counters={eq})");
            }
        }
    }

    [Test]
    public void Wakuranma_LowerTraps_All19Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Owner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var wak = EraDuelEventAuditHarness.CreateActor("Wakuranma", isMale: false);
        var femaleTarget = EraDuelEventAuditHarness.CreateActor("FemaleTarget", isMale: false);
        var maleTarget = EraDuelEventAuditHarness.CreateActor("MaleTarget", isMale: true);

        // Paired trap_f / trap_m (14 events)
        int[] pairedCards = { 40070, 40071, 40072, 40073, 40076, 40081, 40083 };
        foreach (int cardId in pairedCards)
        {
            int[] counters = cardId == 40076 ? new[] { 1, 2 } : new[] { 0 };
            foreach (int c in counters)
            {
                var rf = EraDuelEventAuditHarness.RunDuelEvent(
                    cardId, "trap_f", wak,
                    MakeScopes(owner, opp, source: wak, femaleTarget),
                    WithCounters(c));
                rf.AssertSucceeded($"EraDuel_{cardId}_trap_f (counters={c})");

                var rm = EraDuelEventAuditHarness.RunDuelEvent(
                    cardId, "trap_m", wak,
                    MakeScopes(owner, opp, source: wak, maleTarget),
                    WithCounters(c));
                rm.AssertSucceeded($"EraDuel_{cardId}_trap_m (counters={c})");
            }
        }

        // Solo 40074 events (3 events: nectar_spray, trap_f, trap_m)
        EraDuelEventAuditHarness.RunDuelEvent(40074, "nectar_spray", femaleTarget, MakeScopes(owner, opp, source: wak, femaleTarget))
            .AssertSucceeded("EraDuel_40074_nectar_spray");
        EraDuelEventAuditHarness.RunDuelEvent(40074, "trap_f", femaleTarget, MakeScopes(owner, opp, source: wak, femaleTarget))
            .AssertSucceeded("EraDuel_40074_trap_f");
        EraDuelEventAuditHarness.RunDuelEvent(40074, "trap_m", maleTarget, MakeScopes(owner, opp, source: wak, maleTarget))
            .AssertSucceeded("EraDuel_40074_trap_m");

        // Solo 40084 trap_f / trap_m (2 events, counters 0 & 1)
        foreach (int c in new[] { 0, 1 })
        {
            EraDuelEventAuditHarness.RunDuelEvent(40084, "trap_f", femaleTarget, MakeScopes(owner, opp, source: wak, femaleTarget), WithCounters(c))
                .AssertSucceeded($"EraDuel_40084_trap_f (counters={c})");
            EraDuelEventAuditHarness.RunDuelEvent(40084, "trap_m", maleTarget, MakeScopes(owner, opp, source: wak, maleTarget), WithCounters(c))
                .AssertSucceeded($"EraDuel_40084_trap_m (counters={c})");
        }
    }

    [Test]
    public void Wakuranma_Sera_Rafflesia_Pinguicula_All7Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Owner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var wak = EraDuelEventAuditHarness.CreateActor("Wakuranma", isMale: false);
        var femaleTarget = EraDuelEventAuditHarness.CreateActor("FemaleTarget", isMale: false);
        var maleTarget = EraDuelEventAuditHarness.CreateActor("MaleTarget", isMale: true);

        EraDuelEventAuditHarness.RunDuelEvent(40075, "lure", femaleTarget, MakeScopes(owner, opp, source: wak, femaleTarget))
            .AssertSucceeded("EraDuel_40075_lure");
        EraDuelEventAuditHarness.RunDuelEvent(40075, "ambush", femaleTarget, MakeScopes(owner, opp, source: wak, femaleTarget))
            .AssertSucceeded("EraDuel_40075_ambush");
        EraDuelEventAuditHarness.RunDuelEvent(40076, "scent", wak, MakeScopes(owner, opp, source: wak))
            .AssertSucceeded("EraDuel_40076_scent");

        for (int tier = 0; tier <= 3; tier++)
        {
            EraDuelEventAuditHarness.RunDuelEvent(40077, "coat_f", femaleTarget, MakeScopes(owner, opp, source: wak, femaleTarget), WithCounters(tier))
                .AssertSucceeded($"EraDuel_40077_coat_f (tier={tier})");
            EraDuelEventAuditHarness.RunDuelEvent(40077, "coat_m", maleTarget, MakeScopes(owner, opp, source: wak, maleTarget), WithCounters(tier))
                .AssertSucceeded($"EraDuel_40077_coat_m (tier={tier})");
        }

        EraDuelEventAuditHarness.RunDuelEvent(40077, "harvest_f", femaleTarget, MakeScopes(owner, opp, source: wak, femaleTarget))
            .AssertSucceeded("EraDuel_40077_harvest_f");
        EraDuelEventAuditHarness.RunDuelEvent(40077, "harvest_m", maleTarget, MakeScopes(owner, opp, source: wak, maleTarget))
            .AssertSucceeded("EraDuel_40077_harvest_m");
    }

    [Test]
    public void Wakuranma_Atypus_All12Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Owner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var atypus = EraDuelEventAuditHarness.CreateActor("Atypus", isMale: false, futanari: true);
        var ally = EraDuelEventAuditHarness.CreateActor("AllyWak", isMale: false);
        var femaleTarget = EraDuelEventAuditHarness.CreateActor("FemaleTarget", isMale: false);
        var maleTarget = EraDuelEventAuditHarness.CreateActor("MaleTarget", isMale: true);

        EraDuelEventAuditHarness.RunDuelEvent(40078, "web_lingerie_f", femaleTarget, MakeScopes(owner, opp, source: atypus, femaleTarget))
            .AssertSucceeded("EraDuel_40078_web_lingerie_f");
        EraDuelEventAuditHarness.RunDuelEvent(40078, "web_lingerie_m", maleTarget, MakeScopes(owner, opp, source: atypus, maleTarget))
            .AssertSucceeded("EraDuel_40078_web_lingerie_m");

        EraDuelEventAuditHarness.RunDuelEvent(40078, "ally_attack_f", femaleTarget, MakeScopes(owner, opp, source: ally, femaleTarget))
            .AssertSucceeded("EraDuel_40078_ally_attack_f");
        EraDuelEventAuditHarness.RunDuelEvent(40078, "ally_attack_m", ally, MakeScopes(owner, opp, source: ally, maleTarget))
            .AssertSucceeded("EraDuel_40078_ally_attack_m");

        EraDuelEventAuditHarness.RunDuelEvent(40078, "direct_capture", opp, MakeScopes(owner, opp, source: atypus))
            .AssertSucceeded("EraDuel_40078_direct_capture");
        foreach (int low in new[] { 0, 1 })
        {
            EraDuelEventAuditHarness.RunDuelEvent(40078, "direct_harass", opp, MakeScopes(owner, opp, source: atypus), WithCounters(low))
                .AssertSucceeded($"EraDuel_40078_direct_harass (counters={low})");
        }

        EraDuelEventAuditHarness.RunDuelEvent(40078, "web_capture_f", atypus, MakeScopes(owner, opp, source: atypus, femaleTarget))
            .AssertSucceeded("EraDuel_40078_web_capture_f");
        EraDuelEventAuditHarness.RunDuelEvent(40078, "web_capture_m", atypus, MakeScopes(owner, opp, source: atypus, maleTarget))
            .AssertSucceeded("EraDuel_40078_web_capture_m");

        EraDuelEventAuditHarness.RunDuelEvent(40078, "ep_lingerie", femaleTarget, MakeScopes(owner, opp, source: atypus, femaleTarget))
            .AssertSucceeded("EraDuel_40078_ep_lingerie");
        for (int mode = 0; mode <= 3; mode++)
        {
            EraDuelEventAuditHarness.RunDuelEvent(40078, "ep_bound", femaleTarget, MakeScopes(owner, opp, source: atypus, femaleTarget), WithCounters(mode))
                .AssertSucceeded($"EraDuel_40078_ep_bound (mode={mode})");
        }
        EraDuelEventAuditHarness.RunDuelEvent(40078, "ep_equipped_f", femaleTarget, MakeScopes(owner, opp, source: atypus, femaleTarget))
            .AssertSucceeded("EraDuel_40078_ep_equipped_f");
        EraDuelEventAuditHarness.RunDuelEvent(40078, "ep_equipped_m", maleTarget, MakeScopes(owner, opp, source: atypus, maleTarget))
            .AssertSucceeded("EraDuel_40078_ep_equipped_m");
    }

    [Test]
    public void Wakuranma_Allomerus_Cularia_Nepenthes_All15Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Owner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var wak = EraDuelEventAuditHarness.CreateActor("Wakuranma", isMale: false);
        var femaleTarget = EraDuelEventAuditHarness.CreateActor("FemaleTarget", isMale: false);
        var maleTarget = EraDuelEventAuditHarness.CreateActor("MaleTarget", isMale: true);

        // 40079 Allomerus (4 events)
        foreach (int perm in new[] { 0, 1 })
            EraDuelEventAuditHarness.RunDuelEvent(40079, "control", femaleTarget, MakeScopes(owner, opp, source: wak, femaleTarget), WithCounters(perm))
                .AssertSucceeded($"EraDuel_40079_control (perm={perm})");
        EraDuelEventAuditHarness.RunDuelEvent(40079, "ant_bite", femaleTarget, MakeScopes(owner, opp, source: wak, femaleTarget))
            .AssertSucceeded("EraDuel_40079_ant_bite");
        EraDuelEventAuditHarness.RunDuelEvent(40079, "revive_drain_f", femaleTarget, MakeScopes(owner, opp, source: wak, femaleTarget))
            .AssertSucceeded("EraDuel_40079_revive_drain_f");
        EraDuelEventAuditHarness.RunDuelEvent(40079, "revive_drain_m", maleTarget, MakeScopes(owner, opp, source: wak, maleTarget))
            .AssertSucceeded("EraDuel_40079_revive_drain_m");

        // 40080 Cularia (3 events)
        EraDuelEventAuditHarness.RunDuelEvent(40080, "drag_back", femaleTarget, MakeScopes(owner, opp, source: wak, femaleTarget))
            .AssertSucceeded("EraDuel_40080_drag_back");
        for (int mode = 0; mode <= 3; mode++)
            EraDuelEventAuditHarness.RunDuelEvent(40080, "counter_command", femaleTarget, MakeScopes(owner, opp, source: wak, femaleTarget), WithCounters(mode))
                .AssertSucceeded($"EraDuel_40080_counter_command (mode={mode})");
        EraDuelEventAuditHarness.RunDuelEvent(40080, "counter_command_atk", femaleTarget, MakeScopes(owner, opp, source: wak, femaleTarget))
            .AssertSucceeded("EraDuel_40080_counter_command_atk");

        // 40084 Nepenthes (8 events; trap_f/trap_m tested above)
        EraDuelEventAuditHarness.RunDuelEvent(40084, "negate_marked", femaleTarget, MakeScopes(owner, opp, source: wak, femaleTarget))
            .AssertSucceeded("EraDuel_40084_negate_marked");
        EraDuelEventAuditHarness.RunDuelEvent(40084, "negate_equip", femaleTarget, MakeScopes(owner, opp, source: wak, femaleTarget))
            .AssertSucceeded("EraDuel_40084_negate_equip");
        EraDuelEventAuditHarness.RunDuelEvent(40084, "negate_release_f", femaleTarget, MakeScopes(owner, opp, source: wak, femaleTarget))
            .AssertSucceeded("EraDuel_40084_negate_release_f");
        EraDuelEventAuditHarness.RunDuelEvent(40084, "negate_release_m", maleTarget, MakeScopes(owner, opp, source: wak, maleTarget))
            .AssertSucceeded("EraDuel_40084_negate_release_m");
        EraDuelEventAuditHarness.RunDuelEvent(40084, "negate_unmarked", femaleTarget, MakeScopes(owner, opp, source: wak, femaleTarget))
            .AssertSucceeded("EraDuel_40084_negate_unmarked");
        EraDuelEventAuditHarness.RunDuelEvent(40084, "gy_ambush", femaleTarget, MakeScopes(owner, opp, source: wak, femaleTarget))
            .AssertSucceeded("EraDuel_40084_gy_ambush");
        EraDuelEventAuditHarness.RunDuelEvent(40084, "equip_drain_f", femaleTarget, MakeScopes(owner, opp, source: wak, femaleTarget))
            .AssertSucceeded("EraDuel_40084_equip_drain_f");
        EraDuelEventAuditHarness.RunDuelEvent(40084, "equip_drain_m", maleTarget, MakeScopes(owner, opp, source: wak, maleTarget))
            .AssertSucceeded("EraDuel_40084_equip_drain_m");
    }

    [Test]
    public void Wakuranma_SpellsTraps_All12Events_Succeed()
    {
        var owner = EraDuelEventAuditHarness.CreateActor("Owner", isMale: true);
        var opp = EraDuelEventAuditHarness.CreateActor("Opp", isMale: false);
        var wak = EraDuelEventAuditHarness.CreateActor("Wakuranma", isMale: false);
        var femaleTarget = EraDuelEventAuditHarness.CreateActor("FemaleTarget", isMale: false);
        var maleTarget = EraDuelEventAuditHarness.CreateActor("MaleTarget", isMale: true);

        // 77510 Hunting Ground (2 events)
        foreach (int wcnt in new[] { 1, 2 })
            EraDuelEventAuditHarness.RunDuelEvent(77510, "hunt_mark", femaleTarget, MakeScopes(owner, opp, source: wak, femaleTarget), WithCounters(wcnt))
                .AssertSucceeded($"EraDuel_77510_hunt_mark (wcnt={wcnt})");
        EraDuelEventAuditHarness.RunDuelEvent(77510, "hunt_jar", femaleTarget, MakeScopes(owner, opp, source: wak, femaleTarget))
            .AssertSucceeded("EraDuel_77510_hunt_jar");

        // 99071 Lure of the Honey Hole (4 events)
        EraDuelEventAuditHarness.RunDuelEvent(99071, "lure_f", femaleTarget, MakeScopes(owner, opp, source: wak, femaleTarget))
            .AssertSucceeded("EraDuel_99071_lure_f");
        EraDuelEventAuditHarness.RunDuelEvent(99071, "lure_m", wak, MakeScopes(owner, opp, source: wak, maleTarget))
            .AssertSucceeded("EraDuel_99071_lure_m");
        EraDuelEventAuditHarness.RunDuelEvent(99071, "wall_f", femaleTarget, MakeScopes(owner, opp, source: wak, femaleTarget))
            .AssertSucceeded("EraDuel_99071_wall_f");
        EraDuelEventAuditHarness.RunDuelEvent(99071, "wall_m", wak, MakeScopes(owner, opp, source: wak, maleTarget))
            .AssertSucceeded("EraDuel_99071_wall_m");

        // 99072 Lewd-Coated Honey Hole (6 events)
        EraDuelEventAuditHarness.RunDuelEvent(99072, "capture", femaleTarget, MakeScopes(owner, opp, source: wak, femaleTarget))
            .AssertSucceeded("EraDuel_99072_capture");
        EraDuelEventAuditHarness.RunDuelEvent(99072, "release_f", femaleTarget, MakeScopes(owner, opp, source: wak, femaleTarget))
            .AssertSucceeded("EraDuel_99072_release_f");
        EraDuelEventAuditHarness.RunDuelEvent(99072, "release_m", maleTarget, MakeScopes(owner, opp, source: wak, maleTarget))
            .AssertSucceeded("EraDuel_99072_release_m");
        EraDuelEventAuditHarness.RunDuelEvent(99072, "rehide", wak, MakeScopes(owner, opp, source: wak))
            .AssertSucceeded("EraDuel_99072_rehide");
        EraDuelEventAuditHarness.RunDuelEvent(99072, "ep_play_f", femaleTarget, MakeScopes(owner, opp, source: wak, femaleTarget))
            .AssertSucceeded("EraDuel_99072_ep_play_f");
        EraDuelEventAuditHarness.RunDuelEvent(99072, "ep_play_m", maleTarget, MakeScopes(owner, opp, source: wak, maleTarget))
            .AssertSucceeded("EraDuel_99072_ep_play_m");
    }

    // =========================================================================
    // PART 3: Live OcgDuel Lua Scenarios (Stage.Notify + COM Polarity)
    // =========================================================================

    [Test]
    public void Lua_Traptrix_Nesthole_SqueezeHoney_And_HoleMilk_Fire()
    {
        string lua = WrapLua(@"
Debug.AddCard(99820,0,0,LOCATION_SZONE,0,POS_FACEDOWN)
Debug.AddCard(99823,0,0,LOCATION_SZONE,1,POS_FACEDOWN)
Debug.AddCard(39570,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39571,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(46986414,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(46986414,0,0,LOCATION_DECK,0,POS_FACEDOWN)
");
        bool activatedNest = false;
        bool activatedHoney = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, step) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (p.Player == 0)
                {
                    if (!activatedNest)
                    {
                        int i = EraDuelEventAuditHarness.FindAct(p, 99820);
                        if (i >= 0) { activatedNest = true; return p.Activate(i); }
                    }
                    if (activatedNest && !activatedHoney)
                    {
                        int i = EraDuelEventAuditHarness.FindAct(p, 99823);
                        if (i >= 0) { activatedHoney = true; return p.Activate(i); }
                    }
                    return p.EndPhase();
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int forced = p.Activatable.FindIndex(a => a.Forced);
                if (forced >= 0) return p.Chain(forced);
                if (p.Player == 0 && !activatedNest)
                {
                    int i = EraDuelEventAuditHarness.FindAct(p, 99820);
                    if (i >= 0) { activatedNest = true; return p.Chain(i); }
                }
                return p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:99823:squeeze_honey", out _),
            "Expected duel:99823:squeeze_honey. Hits=" + string.Join(", ", hits.Select(h => h.Id)));
        Assert.IsTrue(
            EraDuelEventAuditHarness.HasHit(hits, "duel:39570:hole_milk", out _) ||
            EraDuelEventAuditHarness.HasHit(hits, "duel:39571:hole_milk", out _),
            "Expected hole_milk in End Phase. Hits=" + string.Join(", ", hits.Select(h => h.Id)));
    }

    [Test]
    public void Lua_Traptrix_59810_SpSummon_And_59812_PredatePlayer_Fire()
    {
        // Scenario 1: Link Summon 59810 (Under Hole - Sera) with 39571 in GY
        string luaSera = WrapLua(@"
Debug.AddCard(39570,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39571,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(59810,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
");
        bool summonedSera = false;
        var (_, hitsSera) = EraDuelEventAuditHarness.RunLuaScenario(luaSera, (p, step) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!summonedSera)
                {
                    int i = EraDuelEventAuditHarness.FindSpSummon(p, 59810);
                    if (i >= 0) { summonedSera = true; return p.SpSummon(i); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int i = EraDuelEventAuditHarness.FindAct(p, 59810);
                return i >= 0 ? p.Chain(i) : p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsSera, "duel:59810:spsummon", out _),
            "Expected duel:59810:spsummon. Hits=" + string.Join(", ", hitsSera.Select(h => h.Id)));

        // Scenario 2: 59812 (Glory Hole - Rafflesia) win condition with 28 copies of 99823 in GY
        var sb = new StringBuilder();
        sb.AppendLine("Debug.AddCard(59812,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)");
        for (int i = 0; i < 28; i++)
            sb.AppendLine("Debug.AddCard(99823,0,0,LOCATION_GRAVE,0,POS_FACEUP)");
        var (_, hitsRaf) = EraDuelEventAuditHarness.RunLuaScenario(WrapLua(sb.ToString()), (p, step) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int i = EraDuelEventAuditHarness.FindAct(p, 59812);
                if (i >= 0) return p.Activate(i);
                return null;
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsRaf, "duel:59812:predate_player", out _),
            "Expected duel:59812:predate_player. Hits=" + string.Join(", ", hitsRaf.Select(h => h.Id)));
    }

    [Test]
    public void Lua_Wakuranma_LowerAttack_Conquered_And_TrapF_Fire()
    {
        // Scenario A: Male attacker (46986414, ATK 2500 > 40070 DEF 2000) -> conquered
        string luaConq = WrapLua(@"
Debug.AddCard(40070,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(46986414,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39570,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39570,1,1,LOCATION_DECK,0,POS_FACEDOWN)
");
        bool attackedA = false;
        var (_, hitsConq) = EraDuelEventAuditHarness.RunLuaScenario(luaConq, (p, step) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (p.Player == 0) return p.EndPhase();
                if (!attackedA) return p.BattlePhase();
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (p.Player == 1 && !attackedA && p.Attackers.Count > 0)
                {
                    attackedA = true;
                    return p.Attack(0);
                }
                return p.Main2();
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int i = EraDuelEventAuditHarness.FindAct(p, 40070);
                return i >= 0 ? p.Chain(i) : p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsConq, "duel:40070:conquered", out _),
            "Expected duel:40070:conquered. Hits=" + string.Join(", ", hitsConq.Select(h => h.Id)));

        // Scenario B: Female attacker (14558127, ATK 0 <= 40070 DEF 2000) -> trap_f
        string luaTrapF = WrapLua(@"
Debug.AddCard(40070,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(14558127,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39570,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39570,1,1,LOCATION_DECK,0,POS_FACEDOWN)
");
        bool attackedB = false;
        var (_, hitsTrapF) = EraDuelEventAuditHarness.RunLuaScenario(luaTrapF, (p, step) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (p.Player == 0) return p.EndPhase();
                if (!attackedB) return p.BattlePhase();
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (p.Player == 1 && !attackedB && p.Attackers.Count > 0)
                {
                    attackedB = true;
                    return p.Attack(0);
                }
                return p.Main2();
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int i = EraDuelEventAuditHarness.FindAct(p, 40070);
                return i >= 0 ? p.Chain(i) : p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hitsTrapF, "duel:40070:trap_f", out _),
            "Expected duel:40070:trap_f. Hits=" + string.Join(", ", hitsTrapF.Select(h => h.Id)));
    }

    [Test]
    public void Lua_Wakuranma_40074_NectarSpray_And_40078_WebLingerie_And_EndPhase_Fire()
    {
        string lua = WrapLua(@"
Debug.AddCard(40074,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(40078,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(14558127,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39570,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39570,1,1,LOCATION_DECK,0,POS_FACEDOWN)
");
        bool used40074 = false;
        bool used40078 = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, step) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (p.Player == 0)
                {
                    if (!used40074)
                    {
                        int i = EraDuelEventAuditHarness.FindAct(p, 40074);
                        if (i >= 0) { used40074 = true; return p.Activate(i); }
                    }
                    if (!used40078)
                    {
                        int i = EraDuelEventAuditHarness.FindAct(p, 40078);
                        if (i >= 0) { used40078 = true; return p.Activate(i); }
                    }
                    return p.EndPhase();
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:40074:nectar_spray", out _),
            "Expected duel:40074:nectar_spray. Hits=" + string.Join(", ", hits.Select(h => h.Id)));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:40078:web_lingerie_f", out _),
            "Expected duel:40078:web_lingerie_f. Hits=" + string.Join(", ", hits.Select(h => h.Id)));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:40078:ep_lingerie", out _),
            "Expected duel:40078:ep_lingerie. Hits=" + string.Join(", ", hits.Select(h => h.Id)));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:40078:ep_bound", out _),
            "Expected duel:40078:ep_bound. Hits=" + string.Join(", ", hits.Select(h => h.Id)));
    }

    [Test]
    public void Lua_Wakuranma_99071_LureM_And_99072_Capture_And_EpPlayM_Fire()
    {
        string lua = WrapLua(@"
Debug.AddCard(40070,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(40071,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(99071,0,0,LOCATION_SZONE,0,POS_FACEDOWN)
Debug.AddCard(99072,0,0,LOCATION_SZONE,1,POS_FACEDOWN)
Debug.AddCard(46986414,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39570,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39570,1,1,LOCATION_DECK,0,POS_FACEDOWN)
");
        bool used99071 = false;
        bool used99072 = false;
        var (_, hits) = EraDuelEventAuditHarness.RunLuaScenario(lua, (p, step) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (p.Player == 0)
                {
                    if (!used99071)
                    {
                        int i = EraDuelEventAuditHarness.FindAct(p, 99071);
                        if (i >= 0) { used99071 = true; return p.Activate(i); }
                    }
                    if (!used99072)
                    {
                        int i = EraDuelEventAuditHarness.FindAct(p, 99072);
                        if (i >= 0) { used99072 = true; return p.Activate(i); }
                    }
                    return p.EndPhase();
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int forced = p.Activatable.FindIndex(a => a.Forced || a.DescKind != 0);
                if (forced >= 0) return p.Chain(forced);
                return p.Pass();
            }
            return EraDuelEventAuditHarness.DefaultSelect(p);
        });

        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:99071:lure_m", out _),
            "Expected duel:99071:lure_m. Hits=" + string.Join(", ", hits.Select(h => h.Id)));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:99072:capture", out _),
            "Expected duel:99072:capture. Hits=" + string.Join(", ", hits.Select(h => h.Id)));
        Assert.IsTrue(EraDuelEventAuditHarness.HasHit(hits, "duel:99072:ep_play_m", out _),
            "Expected duel:99072:ep_play_m. Hits=" + string.Join(", ", hits.Select(h => h.Id)));
    }
}
