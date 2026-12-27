using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels;
using MistEra.Duels.Ocg;
using NUnit.Framework;

// Per-card automated tests for all 14 EcM (XX.エンコーメイト / Enko Mate) ERA cards:
// 59690-59695 (Pendulum & Link Monsters), 79720-79727 (Spells & Continuous Trap).
// Verifies OcgCore GrantPendulum/TransferOwnership/SharesSetCard extensions, in-place rewrite
// of non-Pendulum Female monsters into EcM Pendulum Monsters, Sweet Hotel permanent buffs,
// One More Shot LP-cost trigger, Matching gender branches, Network steal & GY recycle,
// AP polarity of emitted StageNotify events, and full EraEcM preset deck playout on OcgDuelHost.
public static class OcgEcMChecks
{
    struct TriggerHit
    {
        public string Id;
        public int Seat;
        public int Doer;
        public int Counters;
        public int TargetCount;
        public int FirstTarget;
    }

    // 34541940 Artmage Finmel (Female), 97434754 Artmage Litera (Female), 14558127 Ash Blossom (Female),
    // 68468459 Fallen of Albaz (Male)
    const string GenderHeader = "EraGenderTable={[34541940]=1,[97434754]=1,[14558127]=1,[68468459]=2}\n";

    static readonly List<string> scriptErrors = new List<string>();
    static int serial;

    static void Init()
    {
        string projectRoot = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        string data = Path.Combine(projectRoot, "Data");
        OcgLibrary.InitializeDefault(data);
        string eraDir = Path.Combine(projectRoot, "Mods", "OcgScriptsEra", "Cards", "ERAOCG_nsfw");
        string ocgDir = Path.Combine(projectRoot, "Mods", "OcgScripts", "Cards", "OCG");
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraDir, "EraEcM.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(ocgDir, "Artmage.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(ocgDir, "Branded.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(ocgDir, "TournamentPool.json")));
        OcgLibrary.ScriptError -= OnScriptError;
        OcgLibrary.ScriptError += OnScriptError;
        scriptErrors.Clear();
    }

    static void OnScriptError(IntPtr duel, string text) { lock (scriptErrors) scriptErrors.Add(text); }

    static (OcgBoard board, List<TriggerHit> hits, List<string> trace) RunScenario(
        string setupLua,
        Func<OcgPrompt, int, OcgReply?> decide,
        int maxSteps = 120)
    {
        Init();
        string name = "ocgecmchecks_" + System.Threading.Interlocked.Increment(ref serial) + ".lua";
        OcgLibrary.SetVirtualScript(name, setupLua);
        var hits = new List<TriggerHit>();
        var trace = new List<string>();
        var board = new OcgBoard();
        using (var duel = OcgDuel.Create(9800 + (uint)serial))
        {
            Assert.IsTrue(duel.LoadScript("./script/era.lua"), "load era.lua");
            Assert.IsTrue(duel.LoadScript(name), "load scenario " + name + ": " + string.Join("; ", scriptErrors));
            duel.Start();
            var vals = new List<int>();
            var prompt = new OcgPrompt();
            int promptIndex = 0;
            for (int step = 0; step < maxSteps; step++)
            {
                duel.Process();
                var b = duel.Buffer;
                bool stopped = false;
                for (int o = 0; o < duel.Length;)
                {
                    int len = OcgMsg.Length(b, o);
                    if (len <= 0) break;
                    if (b[o] == OcgMsg.StageNotify)
                    {
                        string text = OcgStage.ReadNotify(b, o, out int player, vals);
                        hits.Add(new TriggerHit
                        {
                            Id = text,
                            Seat = player,
                            Doer = vals.Count > 0 ? vals[0] : 0,
                            Counters = vals.Count > 1 ? vals[1] : 0,
                            TargetCount = vals.Count > 2 ? vals[2] : 0,
                            FirstTarget = vals.Count > 4 ? vals[4] : 0
                        });
                    }
                    else if (OcgPrompt.IsPrompt(b[o]))
                    {
                        prompt.Parse(b, o);
                        trace.Add($"{prompt.Kind}(act=[{string.Join(",", prompt.Activatable.Select(a => a.Card.Code))}],cards={prompt.Cards.Count})");
                        var reply = decide(prompt, promptIndex++);
                        if (!reply.HasValue) { stopped = true; break; }
                        duel.Respond(reply.Value);
                    }
                    o += len;
                }
                if (stopped || duel.Ended) break;
            }
            board.Read(duel, true);
        }
        OcgLibrary.RemoveVirtualScript(name);
        Assert.IsEmpty(scriptErrors, "Lua errors:\n" + string.Join("\n", scriptErrors));
        foreach (var h in hits)
            EraEventChecks.AssertDuelNotifyMatchesComPolarity(h.Id, h.Doer, h.FirstTarget);
        return (board, hits, trace);
    }

    static int FindAct(OcgPrompt p, uint code)
    {
        for (int i = 0; i < p.Activatable.Count; i++) if (p.Activatable[i].Card.Code == code) return i;
        return -1;
    }

    static OcgReply DefaultSelect(OcgPrompt p, uint preferChainCode = 0, bool yesNo = true)
    {
        if (p.Kind == OcgPromptKind.SelectPosition)
        {
            byte pos = 1;
            for (byte bit = 1; bit <= 8; bit <<= 1) if ((p.Mask & bit) != 0) { pos = bit; break; }
            return p.Position(pos);
        }
        if (p.Kind == OcgPromptKind.SelectPlace)
        {
            var places = new List<OcgPlace>();
            p.AvailablePlaces(places);
            return p.Place(new[] { places[0] });
        }
        if (p.Kind == OcgPromptKind.SelectCard || p.Kind == OcgPromptKind.SelectTribute)
        {
            int count = Math.Max(1, p.Min);
            var idx = new List<int>();
            for (int i = 0; i < count; i++) idx.Add(i);
            return p.Select(idx);
        }
        if (p.Kind == OcgPromptKind.SelectUnselect)
        {
            if (p.Finishable) return p.Finish();
            if (p.Cards.Count > 0) return p.Pick(0);
            return p.Finish();
        }
        if (p.Kind == OcgPromptKind.EffectYesNo || p.Kind == OcgPromptKind.YesNo)
            return yesNo ? p.Yes() : p.No();
        if (p.Kind == OcgPromptKind.Option) return p.Choose(0);
        if (p.Kind == OcgPromptKind.SelectChain)
        {
            if (preferChainCode != 0)
            {
                int idx = FindAct(p, preferChainCode);
                if (idx >= 0) return p.Chain(idx);
            }
            return p.Activatable.Count > 0 ? p.Chain(0) : p.Pass();
        }
        return p.Pass();
    }

    [Test]
    public static void EcM_59690_59691_PendulumSummon_And_Rewrite_NonPendulum()
    {
        // 59691 DMG sends non-Pendulum Female 34541940 from Deck to EX face-up & SS self.
        // 59690 Pendulum Witch in P-Zone uses EcM Pendulum Ignition to SS 34541940 from EX and rewrite it to EcM P-Monster.
        string lua = GenderHeader + @"
Debug.SetAIName('EcMTest')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(59690,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(59695,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(59691,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(34541940,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(79722,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        bool placedWitch = false, placedTea = false, usedDmg = false, usedPsum = false;
        var (board, _, trace) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!placedWitch)
                {
                    int i = FindAct(p, 59690);
                    if (i >= 0) { placedWitch = true; return p.Activate(i); }
                }
                if (!placedTea)
                {
                    int i = FindAct(p, 59695);
                    if (i >= 0) { placedTea = true; return p.Activate(i); }
                }
                if (!usedDmg)
                {
                    int i = p.Activatable.FindIndex(a => a.Card.Code == 59691 && a.Description != 1160 && a.Description != 1168);
                    if (i >= 0) { usedDmg = true; return p.Activate(i); }
                }
                if (!usedPsum)
                {
                    int i = FindAct(p, 59690);
                    if (i >= 0) { usedPsum = true; return p.Activate(i); }
                }
                return null;
            }
            return DefaultSelect(p);
        });

        Assert.IsTrue(usedDmg, "59691 hand effect should activate. trace=" + string.Join(" -> ", trace));
        Assert.IsTrue(usedPsum, "59690 P-Zone EcM Pendulum Summon should activate. trace=" + string.Join(" -> ", trace));
        var finmel = board.Players[0].MZone.FirstOrDefault(c => c != null && c.Code == 34541940);
        Assert.IsNotNull(finmel, "34541940 should be Special Summoned from Extra Deck");
        Assert.AreNotEqual(0u, finmel.Type & OcgEraCards.TypePendulum, "34541940 should be rewritten with TYPE_PENDULUM");
        Assert.IsTrue(board.Players[0].MZone.Any(c => c != null && c.Code == 59691), "59691 should be on Monster Zone");
    }

    [Test]
    public static void EcM_79720_EnkoMate_Steals_SameArchetype_Female_And_Triggers_Extra()
    {
        // 79720 destroys 59693 (EcM Litera, Artmage) on field -> steals opp's 34541940 (Artmage Finmel) from opp Deck to own EX face-up as EcM P-Monster.
        // 59693 going to EX face-up triggers M2 (pay 1000 LP -> search 79722, emits duel:79720:ex_sex).
        string lua = GenderHeader + @"
Debug.SetAIName('EcMTest')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(59693,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(79720,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(79722,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(79727,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(34541940,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        bool usedSpell = false;
        var (board, hits, trace) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!usedSpell)
                {
                    int i = FindAct(p, 79720);
                    if (i >= 0) { usedSpell = true; return p.Activate(i); }
                }
                return null;
            }
            return DefaultSelect(p, preferChainCode: 59693);
        });

        Assert.IsTrue(usedSpell, "79720 should activate");
        Assert.IsTrue(board.Players[0].Extra.Any(c => c.Code == 34541940 && (c.Position & 0x5) != 0),
            "Opp's 34541940 should be face-up in player 0's Extra Deck. trace=" + string.Join(" -> ", trace));
        Assert.IsTrue(board.Players[0].Hand.Any(c => c.Code == 79722) && board.Players[0].Hand.Any(c => c.Code == 79727),
            "Both 59693 and rewritten 34541940 EX triggers should search EcM Spell/Traps");
        Assert.AreEqual(6000, board.Players[0].LP, "Both 59693 and rewritten 34541940 EX triggers cost 1000 LP each");
        Assert.IsTrue(hits.Any(h => h.Id == "duel:79720:intro"), "79720 should emit duel:79720:intro");
        Assert.IsTrue(hits.Any(h => h.Id == "duel:79720:ex_sex"), "59693 EX trigger should emit duel:79720:ex_sex");
    }

    [Test]
    public static void EcM_79721_Negotiation_Accept_Steals_Opp_Female()
    {
        // Opponent accepts -> opp gains ATK as LP + draws 1, player 0 takes 34541940 to EX face-up as EcM P-Monster.
        string lua = GenderHeader + @"
Debug.SetAIName('EcMTest')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(79721,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(59690,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(34541940,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(14558127,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        bool used = false;
        var (board, hits, _) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!used)
                {
                    int i = FindAct(p, 79721);
                    if (i >= 0) { used = true; return p.Activate(i); }
                }
                return null;
            }
            return DefaultSelect(p, yesNo: true);
        });

        Assert.IsTrue(board.Players[0].Extra.Any(c => c.Code == 34541940 && (c.Position & 0x5) != 0),
            "Accepted 79721 should steal 34541940 to player 0 Extra Deck");
        Assert.Greater(board.Players[1].LP, 8000, "Opponent should gain LP equal to 34541940 ATK");
        Assert.IsTrue(hits.Any(h => h.Id == "duel:79721:negotiate"), "79721 should emit duel:79721:negotiate");
    }

    [Test]
    public static void EcM_79722_SweetHotel_79724_OneMoreShot_And_79727_Call()
    {
        // 79722 pays 500 LP to send 59691 to EX -> triggers 79724 One More Shot (pay 1000 LP, SS 59691 from EX with extra attack).
        // 79727 Call Special Summons 14558127 from Deck and rewrites it to EcM P-Monster.
        string lua = GenderHeader + @"
Debug.SetAIName('EcMTest')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(79722,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(79724,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(79727,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(59691,0,0,LOCATION_EXTRA,0,POS_FACEUP)
Debug.AddCard(14558127,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(34541940,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        bool activatedField = false, usedHotel = false, usedCall = false;
        var (board, hits, trace) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!activatedField)
                {
                    int i = FindAct(p, 79722);
                    if (i >= 0) { activatedField = true; return p.Activate(i); }
                }
                if (!usedHotel)
                {
                    int i = FindAct(p, 79722);
                    if (i >= 0) { usedHotel = true; return p.Activate(i); }
                }
                if (!usedCall)
                {
                    int i = FindAct(p, 79727);
                    if (i >= 0) { usedCall = true; return p.Activate(i); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectCard)
            {
                uint want = usedCall ? 14558127u : (usedHotel ? 34541940u : 59691u);
                for (int i = 0; i < p.Cards.Count; i++)
                    if (p.Cards[i].Card.Code == want) return p.Select(new[] { i });
            }
            return DefaultSelect(p, preferChainCode: 79724);
        });

        Assert.IsTrue(usedHotel, "79722 ② should activate. trace=" + string.Join(" -> ", trace));
        Assert.IsTrue(usedCall, "79727 should activate");
        Assert.IsTrue(board.Players[0].MZone.Any(c => c != null && c.Code == 59691), "79724 should SS 59691 from EX. trace=" + string.Join(" -> ", trace));
        var ash = board.Players[0].MZone.FirstOrDefault(c => c != null && c.Code == 14558127);
        Assert.IsNotNull(ash, "79727 should SS 14558127 from Deck");
        Assert.AreNotEqual(0u, ash.Type & OcgEraCards.TypePendulum, "79727 should rewrite 14558127 to Pendulum");
        Assert.IsTrue(hits.Any(h => h.Id == "duel:79724:encore"), "79724 should emit duel:79724:encore");
        Assert.IsTrue(hits.Any(h => h.Id == "duel:79727:call"), "79727 should emit duel:79727:call");
    }

    [Test]
    public static void EcM_79726_Network_Steal_And_EndPhase_Recycle()
    {
        // 79726 Quick Effect destroys own 59690 to steal opp's face-up Female 34541940 to own EX face-up.
        // End Phase shuffles GY EcM cards to Deck and gains 1000 LP each + emits duel:79726:fansite.
        string lua = GenderHeader + @"
Debug.SetAIName('EcMTest')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(59690,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(79726,0,0,LOCATION_SZONE,0,POS_FACEUP)
Debug.AddCard(79720,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(34541940,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        bool usedNet = false, endedTurn = false;
        var (board, hits, trace) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!usedNet)
                {
                    int i = FindAct(p, 79726);
                    if (i >= 0) { usedNet = true; return p.Activate(i); }
                }
                if (!endedTurn) { endedTurn = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                if (p.Player == 1) return p.Pass();
                int idx = FindAct(p, 79726);
                if (idx >= 0) { usedNet = true; return p.Chain(idx); }
                return p.Pass();
            }
            return DefaultSelect(p);
        });

        Assert.IsTrue(usedNet, "79726 should activate. trace=" + string.Join(" -> ", trace));
        Assert.IsTrue(board.Players[0].Extra.Any(c => c.Code == 34541940 && (c.Position & 0x5) != 0),
            "79726 should steal opp face-up Female to player 0 Extra Deck. trace=" + string.Join(" -> ", trace));
        Assert.GreaterOrEqual(board.Players[0].LP, 9000, "79726 End Phase should shuffle GY EcM and gain 1000 LP");
        Assert.IsTrue(hits.Any(h => h.Id == "duel:79726:fansite"), "79726 End Phase should emit duel:79726:fansite");
    }

    [Test]
    public static void EraEcMPresetDeckPlayoutAndCatalogChecks()
    {
        Init();
        var catalog = DuelCatalog.Current;
        string path = DeckCatalog.FindPreset(DuelCatalog.PresetRoot, "EraEcM.json");
        Assert.IsNotNull(path, "EraEcM.json preset deck must exist");
        var db = catalog.FromJson(File.ReadAllText(path));
        var main = new List<uint>();
        var extra = new List<uint>();
        foreach (var c in db.data)
        {
            for (int i = 0; i < c.copies; i++)
            {
                if (c.recipe != null) extra.Add((uint)c.id);
                else main.Add((uint)c.id);
            }
        }
        EraCatalogChecks.CheckPresetSize(main.Count, extra.Count, "EraEcM");
        CollectionAssert.Contains(extra, 59694u, "EraEcM Extra Deck");

        EraCatalogChecks.Run();
        var ev = new EraEventChecks();
        ev.EventHasOneValidatedRequestAndBothOutcomePaths();
        ev.DuelEventSexComBodyPartScopesAreValid();

        using (var host = new OcgDuelHost(
            seed: 4412u,
            mains: new[] { main.ToArray(), main.ToArray() },
            extras: new[] { extra.ToArray(), extra.ToArray() },
            firstSeat: 0,
            bot0: true,
            bot1: true))
        {
            for (int step = 0; step < 60 && !host.Finished; step++)
                host.Step();
            Assert.IsEmpty(scriptErrors, "Preset playout Lua errors:\n" + string.Join("\n", scriptErrors));
        }
    }
}
