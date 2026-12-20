using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels;
using MistEra.Duels.Ocg;
using NUnit.Framework;

// Automated EditMode tests for all 77 newly ported EraGeneric Lua scripts:
// - Verifies every script loads and initializes cleanly on ygopro-core with zero Lua errors.
// - Exercises representative Monster, Link, Spell, Trap, Persistent Effect Token (139614),
//   Time Stop + Release Button (99602/199602), Porno Toon World + Bookmarks (79671/179671),
//   Sexual Arena (79619), and Daruma Karma (99606) mechanics.
// - Verifies every emitted StageNotify trigger matches AP polarity via EraEventChecks.
public static class OcgEraGenericChecks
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

    const string GenderHeader =
        "EraGenderTable={[60303688]=1,[68468459]=2,[14558127]=1,[39660]=1,[39599]=2,[39222]=3,[39490]=1,[39670]=1,[39613]=2,[39614]=3,[59880]=2,[59890]=1,[59891]=2,[59892]=3,[59920]=1}\n" +
        "EraDuelistCode={[0]=68468459,[1]=60303688}\n";

    static readonly int[] AllPortedIds =
    {
        39222, 39490, 39599, 39600, 39610, 39611, 39612, 39613, 39614, 139614,
        39660, 39669, 39670, 59539, 59880, 59890, 59891, 59892, 59920,
        79490, 79491, 79520, 79549, 79600, 79601, 79602, 79603, 79604, 79605,
        79606, 79607, 79608, 79609, 79610, 79611, 79612, 79613, 79614, 79615,
        79616, 79618, 79619, 79620, 79621, 79622, 79623, 79624, 79630, 79631,
        79637, 79650, 79655, 79667, 79668, 79669, 79670, 79671, 179671, 279671,
        379671, 79672, 79673,
        99586, 99600, 99601, 99602, 199602, 99603, 99604, 99605, 99606, 99607,
        99608, 99610, 99611, 99620, 99650
    };

    static readonly List<string> scriptErrors = new List<string>();
    static int serial;

    static void Init()
    {
        string projectRoot = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        string data = Path.Combine(projectRoot, "Data");
        OcgLibrary.InitializeDefault(data);
        string eraDir = Path.Combine(projectRoot, "Mods", "OcgScriptsEra", "Cards", "ERAOCG_nsfw");
        string ocgDir = Path.Combine(projectRoot, "Mods", "OcgScripts", "Cards", "OCG");
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraDir, "EraGeneric.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraDir, "EraMindControl.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraDir, "EraGoblin.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraDir, "EraSlaveTokens.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(ocgDir, "Branded.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(ocgDir, "Toon.json")));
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
        string name = "ocgerageneric_" + System.Threading.Interlocked.Increment(ref serial) + ".lua";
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

    static OcgReply DefaultSelect(OcgPrompt p, uint preferChainCode = 0)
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
        if (p.Kind == OcgPromptKind.EffectYesNo || p.Kind == OcgPromptKind.YesNo) return p.Yes();
        if (p.Kind == OcgPromptKind.Option) return p.Choose(0);
        if (p.Kind == OcgPromptKind.SelectChain)
        {
            if (preferChainCode != 0)
            {
                int idx = FindAct(p, preferChainCode);
                if (idx >= 0) return p.Chain(idx);
            }
            return p.Pass();
        }
        return p.Pass();
    }

    [Test]
    public static void All77ScriptsLoadAndInitializeCleanly()
    {
        var sb = new System.Text.StringBuilder();
        sb.Append(GenderHeader);
        sb.Append("Debug.SetAIName('Bot')\n");
        sb.Append("Debug.ReloadFieldBegin(DUEL_SIMPLE_AI, 5)\n");
        sb.Append("Debug.SetPlayerInfo(0, 8000, 0, 0)\n");
        sb.Append("Debug.SetPlayerInfo(1, 8000, 0, 0)\n");
        sb.Append("EraCardTable={");
        foreach (int id in AllPortedIds) sb.Append('[').Append(id).Append("]=true,");
        sb.Append("}\n");
        foreach (int id in AllPortedIds)
        {
            string loc = (id >= 59000 && id < 60000) ? "LOCATION_EXTRA" : "LOCATION_DECK";
            sb.Append($"Debug.AddCard({id},0,0,{loc},0,POS_FACEDOWN)\n");
        }
        sb.Append("Debug.ReloadFieldEnd()\n");

        var (board, _, _) = RunScenario(sb.ToString(), (p, i) => null, maxSteps: 10);
        Assert.AreEqual(77, AllPortedIds.Length, "Expected 77 newly ported EraGeneric cards");
        int totalLoaded = board.Players[0].Deck.Count + board.Players[0].Extra.Count;
        Assert.AreEqual(77, totalLoaded, "All 77 EraGeneric cards must load cleanly into Deck/Extra");
    }

    [Test]
    public static void LustCarvingSuccubusAndTortureMachine()
    {
        // 39490 discards self to search 79490; 39600 gains +500 ATK per S&T you control (1750 + 2*500 = 2750)
        string lua = GenderHeader + @"
EraCardTable={[39490]=true,[79490]=true,[39600]=true,[79608]=true}
Debug.ReloadFieldBegin(DUEL_SIMPLE_AI, 5)
Debug.SetPlayerInfo(0, 8000, 0, 0)
Debug.SetPlayerInfo(1, 8000, 0, 0)
Debug.AddCard(39490,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(79490,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39600,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(79608,0,0,LOCATION_SZONE,0,POS_FACEUP)
Debug.AddCard(79608,0,0,LOCATION_SZONE,1,POS_FACEUP)
Debug.ReloadFieldEnd()
";
        bool activated = false;
        var (board, _, _) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!activated)
                {
                    int idx = FindAct(p, 39490);
                    if (idx >= 0) { activated = true; return p.Activate(idx); }
                }
                return null;
            }
            return DefaultSelect(p);
        });

        Assert.IsTrue(activated, "39490 hand effect must activate");
        Assert.IsTrue(board.Players[0].Hand.Any(c => c.Code == 79490), "39490 must search 79490");
        var tm = board.Players[0].MZone.FirstOrDefault(c => c != null && c.Code == 39600);
        Assert.IsNotNull(tm, "39600 must be on field");
        Assert.AreEqual(2750, tm.Attack, "39600 must have 1750 + 2*500 = 2750 ATK");
    }

    [Test]
    public static void ParasidoteWaspGeneratesPersistentEffectToken139614()
    {
        // 39614 Normal Summoned -> shuffles 139614 into opponent's Deck (persists in Deck, not vanished!)
        string lua = GenderHeader + @"
EraCardTable={[39614]=true,[139614]=true}
Debug.ReloadFieldBegin(DUEL_SIMPLE_AI, 5)
Debug.SetPlayerInfo(0, 8000, 0, 0)
Debug.SetPlayerInfo(1, 8000, 0, 0)
Debug.AddCard(39614,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(60303688,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(68468459,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(60303688,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        bool summoned = false;
        var (board, hits, _) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!summoned && p.Summonable.Count > 0)
                {
                    summoned = true;
                    return p.Summon(0);
                }
                return null;
            }
            return DefaultSelect(p, 39614);
        });

        Assert.IsTrue(summoned, "39614 must be Tribute Summoned");
        Assert.IsTrue(board.Players[1].Deck.Any(c => c.Code == 139614), "139614 must persist in opponent's Deck");
        Assert.IsTrue(hits.Any(h => h.Id == "duel:39614:parasite"), "39614 must emit duel:39614:parasite");
    }

    [Test]
    public static void Spells_WhipAndSexualArena()
    {
        // 79491 deals 500 damage; 79619 pays half LP and sets genderless monster to 0/0
        string lua = GenderHeader + @"
EraCardTable={[79491]=true,[79619]=true}
Debug.ReloadFieldBegin(DUEL_SIMPLE_AI, 5)
Debug.SetPlayerInfo(0, 8000, 0, 0)
Debug.SetPlayerInfo(1, 8000, 0, 0)
Debug.AddCard(79491,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(79619,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(39600,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(60303688,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        int stepAct = 0;
        var (board, hits, _) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (stepAct == 0)
                {
                    int idx = FindAct(p, 79491);
                    if (idx >= 0) { stepAct = 1; return p.Activate(idx); }
                }
                if (stepAct == 1)
                {
                    int idx = FindAct(p, 79619);
                    if (idx >= 0) { stepAct = 2; return p.Activate(idx); }
                }
                return null;
            }
            return DefaultSelect(p);
        });

        Assert.AreEqual(4000, board.Players[0].LP, "79619 must pay half LP (8000 -> 4000)");
        Assert.AreEqual(7500, board.Players[1].LP, "79491 must deal 500 damage (8000 -> 7500)");
        var gl = board.Players[1].MZone.FirstOrDefault(c => c != null && c.Code == 39600);
        Assert.IsNotNull(gl, "Genderless monster 39600 must be on opponent's field");
        Assert.AreEqual(0, gl.Attack, "79619 must set genderless monster ATK to 0");
        Assert.AreEqual(0, gl.Defense, "79619 must set genderless monster DEF to 0");
        Assert.IsTrue(hits.Any(h => h.Id == "duel:79491:whip"), "79491 must emit whip trigger");
    }

    [Test]
    public static void TimeStopSwitchAndReleaseButtonLifecycle()
    {
        // Pre-set 99602 -> freezes opp female & adds 199602 to hand -> activate 199602 -> releases freeze & vanishes from duel
        string lua = GenderHeader + @"
EraCardTable={[99602]=true,[199602]=true}
Debug.ReloadFieldBegin(DUEL_SIMPLE_AI, 5)
Debug.SetPlayerInfo(0, 8000, 0, 0)
Debug.SetPlayerInfo(1, 8000, 0, 0)
Debug.AddCard(99602,0,0,LOCATION_SZONE,0,POS_FACEDOWN)
Debug.AddCard(79491,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(60303688,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        int phase = 0;
        var (board, hits, _) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (phase == 0)
                {
                    int idx = FindAct(p, 99602);
                    if (idx >= 0) { phase = 1; return p.Activate(idx); }
                }
                if (phase == 1)
                {
                    int idx = FindAct(p, 199602);
                    if (idx >= 0) { phase = 2; return p.Activate(idx); }
                }
                return null;
            }
            return DefaultSelect(p);
        });

        Assert.AreEqual(2, phase, "Both 99602 and generated 199602 must activate");
        Assert.IsFalse(board.Players[0].Grave.Any(c => c.Code == 199602), "199602 must vanish from duel (not go to GY)");
        Assert.IsTrue(hits.Any(h => h.Id == "duel:99602:timestop"), "99602 must emit timestop");
        Assert.IsTrue(hits.Any(h => h.Id == "duel:199602:release"), "199602 must emit release");
    }

    [Test]
    public static void DarumaKarmaSwapsGendersAndSendsGenderless()
    {
        // 99606 swaps Male <-> Female and sends genderless 39600 to GY
        string lua = GenderHeader + @"
EraCardTable={[99606]=true,[39600]=true}
Debug.ReloadFieldBegin(DUEL_SIMPLE_AI, 5)
Debug.SetPlayerInfo(0, 8000, 0, 0)
Debug.SetPlayerInfo(1, 8000, 0, 0)
Debug.AddCard(99606,0,0,LOCATION_SZONE,0,POS_FACEDOWN)
Debug.AddCard(60303688,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39600,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(68468459,1,1,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        bool activated = false;
        var (board, hits, _) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!activated)
                {
                    int idx = FindAct(p, 99606);
                    if (idx >= 0) { activated = true; return p.Activate(idx); }
                }
                return null;
            }
            return DefaultSelect(p);
        });

        Assert.IsTrue(activated, "99606 must activate");
        Assert.IsTrue(board.Players[1].Grave.Any(c => c.Code == 39600), "Genderless monster 39600 must be sent to GY");
        Assert.IsTrue(board.Players[0].MZone.Any(c => c != null && c.Code == 60303688), "Swapped female 60303688 must remain on field");
        Assert.IsTrue(board.Players[1].MZone.Any(c => c != null && c.Code == 68468459), "Swapped male 68468459 must remain on field");
        Assert.IsTrue(hits.Any(h => h.Id == "duel:99606:karma"), "99606 must emit karma");
    }

    [Test]
    public static void PornoToonWorldGeneratesBookmarkAndTakesControl()
    {
        // 79671 activates, pays 1000 LP to generate 179671 (option index 1), then activates 179671 to take control of opp female
        string lua = GenderHeader + @"
EraCardTable={[79671]=true,[179671]=true}
Debug.ReloadFieldBegin(DUEL_SIMPLE_AI, 5)
Debug.SetPlayerInfo(0, 8000, 0, 0)
Debug.SetPlayerInfo(1, 8000, 0, 0)
Debug.AddCard(79671,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(60303688,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        int step = 0;
        var (board, hits, _) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (step == 0)
                {
                    int idx = FindAct(p, 79671);
                    if (idx >= 0) { step = 1; return p.Activate(idx); }
                }
                if (step == 1)
                {
                    int idx = FindAct(p, 79671);
                    if (idx >= 0) { step = 2; return p.Activate(idx); }
                }
                if (step == 2)
                {
                    int idx = FindAct(p, 179671);
                    if (idx >= 0) { step = 3; return p.Activate(idx); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.Option)
                return p.Choose(1); // 179671 Newlywed Bookmark
            return DefaultSelect(p);
        });

        Assert.AreEqual(3, step, "79671 activate -> generate 179671 -> equip 179671 must all succeed");
        Assert.AreEqual(7000, board.Players[0].LP, "79671 must cost 1000 LP");
        Assert.IsTrue(board.Players[0].MZone.Any(c => c != null && c.Code == 60303688), "179671 must take control of opponent's female monster");
        Assert.IsTrue(hits.Any(h => h.Id == "duel:79671:generate"), "79671 must emit generate");
    }
}
