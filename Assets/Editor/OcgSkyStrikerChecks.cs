using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using NUnit.Framework;

// Per-card automated tests for Sky Striker (OCG) + A-Sky Striker (ERA 05.A閃刀):
// - All 11 handwritten ERA Lua scripts (39710-39716, 99810-99813) + 139714 persistent ERA Token
// - Bidirectional setcode unification (A闪刀 -> 闪刀 0x115, A闪刀姬 -> 闪刀姬 0x1115, Azalea 0xE13)
// - Link-1 Sky Striker pilot inheritance (Hornet Drones default Raye, Roze -> Kagari -> Shizuku chain)
// - Link-2 Zeke multi-character pilot storage & StageNotify payloads
// - AP polarity validation via EraEventChecks.AssertDuelNotifyMatchesComPolarity
// - Full EraASkyStriker preset deck playout on OcgDuelHost
public static class OcgSkyStrikerChecks
{
    struct TriggerHit
    {
        public string Id;
        public int Seat;
        public int Doer;
        public int Counters;
        public int TargetCount;
        public int FirstTarget;
        public int[] RawValues;
    }

    static readonly List<string> scriptErrors = new List<string>();
    static int serial;

    static void Init()
    {
        string data = Path.Combine(Directory.GetParent(UnityEngine.Application.dataPath).FullName, "Data");
        OcgLibrary.InitializeDefault(data);
        string mods = Path.Combine(Directory.GetParent(data).FullName, "Mods");
        string era = Path.Combine(mods, "OcgScriptsEra", "Cards");
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(mods, "OcgScripts", "Cards", "OCG", "SkyStriker.json")));
        foreach (string module in new[] { "EraASkyStriker", "EraGeneric", "EraGoblin" })
            OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(era, "ERAOCG_nsfw", module + ".json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(era, "ERAOCG_original", "EraOriginalSkyStriker.json")));
        OcgLibrary.ScriptError -= OnScriptError;
        OcgLibrary.ScriptError += OnScriptError;
        scriptErrors.Clear();
    }

    static void OnScriptError(IntPtr duel, string text) { lock (scriptErrors) scriptErrors.Add(text); }

    static string WrapScenario(string bodyLua)
    {
        var sb = new System.Text.StringBuilder("EraGenderTable={");
        int[] females = { 26077387, 37351133, 63288573, 90673288, 8491308, 12421694, 25072579, 75147529, 98462037, 63013339, 56741506, 52340445,
                          39710, 39712, 39713, 39714, 139714, 39715, 39716, 59500, 12001, 39823, 14558127 };
        int[] males = { 39650, 39651 };
        foreach (int id in females) sb.Append('[').Append(id).Append("]=1,");
        foreach (int id in males) sb.Append('[').Append(id).Append("]=2,");
        sb.Append("}\nEraCharacterTable={");
        foreach (int id in OcgLibrary.AllCharacterCardIds()) sb.Append('[').Append(id).Append("]=true,");
        sb.Append("}\nDebug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)\n");
        sb.Append("Debug.SetPlayerInfo(0,8000,0,0)\n");
        sb.Append("Debug.SetPlayerInfo(1,8000,0,0)\n");
        sb.Append(bodyLua);
        sb.Append("\nDebug.ReloadFieldEnd()\n");
        sb.Append("if Era and Era.InstallMaterialEvents then Era.InstallMaterialEvents() end\n");
        return sb.ToString();
    }

    static (OcgBoard board, List<TriggerHit> hits) RunScenario(string bodyLua, Func<OcgPrompt, int, OcgReply?> decide, int maxSteps = 80)
    {
        Init();
        string name = "ocgskystrikerchecks_" + System.Threading.Interlocked.Increment(ref serial) + ".lua";
        OcgLibrary.SetVirtualScript(name, WrapScenario(bodyLua));
        var hits = new List<TriggerHit>();
        var board = new OcgBoard();
        using (var duel = OcgDuel.Create(4000 + (uint)serial))
        {
            Assert.IsTrue(duel.LoadScript("./script/era.lua"), "load era.lua");
            Assert.IsTrue(duel.LoadScript(name), "load scenario " + name);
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
                            FirstTarget = vals.Count > 4 ? vals[4] : 0,
                            RawValues = vals.ToArray()
                        });
                    }
                    else if (OcgPrompt.IsPrompt(b[o]))
                    {
                        prompt.Parse(b, o);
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
        Assert.IsEmpty(scriptErrors, string.Join("\n", scriptErrors));
        foreach (var h in hits)
        {
            if (h.Id.StartsWith("duel:0:")) continue;
            EraEventChecks.AssertDuelNotifyMatchesComPolarity(h.Id, h.Doer, h.FirstTarget);
        }
        return (board, hits);
    }

    static bool HasHit(List<TriggerHit> hits, string id, out TriggerHit found)
    {
        foreach (var h in hits) if (h.Id == id) { found = h; return true; }
        found = default;
        return false;
    }

    static int FindAct(OcgPrompt p, uint code)
    {
        for (int i = 0; i < p.Activatable.Count; i++) if (p.Activatable[i].Card.Code == code) return i;
        return -1;
    }

    static int FindSp(OcgPrompt p, uint code)
    {
        for (int i = 0; i < p.SpSummonable.Count; i++) if (p.SpSummonable[i].Code == code) return i;
        return -1;
    }

    static int FindCard(OcgPrompt p, uint code)
    {
        for (int i = 0; i < p.Cards.Count; i++) if (p.Cards[i].Card.Code == code) return i;
        return -1;
    }

    static OcgCardInfo FindMZone(OcgPlayerBoard pb, uint code)
    {
        foreach (var c in pb.MZone) if (c != null && c.Code == code) return c;
        return null;
    }

    static OcgReply DefaultSelect(OcgPrompt p)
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
        if (p.Kind == OcgPromptKind.SelectUnselect)
        {
            if (p.Finishable) return p.Finish();
            return p.Cards.Count > 0 ? p.Pick(0) : p.Finish();
        }
        if (p.Kind == OcgPromptKind.SelectCard || p.Kind == OcgPromptKind.SelectTribute)
        {
            var idx = new List<int>();
            for (int i = 0; i < Math.Max(1, p.Min); i++) idx.Add(i);
            return p.Select(idx);
        }
        if (p.Kind == OcgPromptKind.EffectYesNo || p.Kind == OcgPromptKind.YesNo) return p.Yes();
        if (p.Kind == OcgPromptKind.Option) return p.Choose(0);
        if (p.Kind == OcgPromptKind.SelectChain) return p.Activatable.Count > 0 ? p.Chain(0) : p.Pass();
        return p.Pass();
    }

    [Test]
    public static void C39710_Azalea_InherentSS_Search_And_GropeRecover()
    {
        string lua = @"
Debug.AddCard(39710,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(99810,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(99813,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(26077387,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
";
        bool groped = false;
        var (board, hits) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int sp = FindSp(p, 39710);
                if (sp >= 0) return p.SpSummon(sp);
                int act = FindAct(p, 39710);
                if (act >= 0 && !groped) { groped = true; return p.Activate(act); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int act = FindAct(p, 39710);
                return act >= 0 ? p.Chain(act) : p.Pass();
            }
            return DefaultSelect(p);
        });
        Assert.IsNotNull(FindMZone(board.Players[0], 39710));
        Assert.IsTrue(board.Players[0].Hand.Any(c => c.Code == 99810), "searched 99810 from Deck");
        Assert.IsTrue(board.Players[0].Hand.Any(c => c.Code == 99813), "recovered 99813 from GY");
        var oppRaye = FindMZone(board.Players[1], 26077387);
        Assert.IsNotNull(oppRaye);
        Assert.AreEqual(0, oppRaye.Attack, "opp Raye lost 1500 ATK (1500 -> 0)");
        Assert.IsTrue(HasHit(hits, "duel:39710:breast_grope", out var h));
        Assert.AreEqual(26077387, h.FirstTarget);
    }

    [Test]
    public static void C39711_ShowStage_Debuff_And_PositionForce()
    {
        string lua = @"
Debug.AddCard(39711,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39710,0,0,LOCATION_MZONE,1,POS_FACEUP_DEFENSE)
Debug.AddCard(26077387,1,1,LOCATION_MZONE,0,POS_FACEUP_DEFENSE)
Debug.AddCard(39710,1,1,LOCATION_DECK,0,POS_FACEDOWN)
";
        bool ended = false;
        var (board, hits) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!ended) { ended = true; return p.EndPhase(); }
                return null;
            }
            return p.Pass();
        });
        var ownAzalea = FindMZone(board.Players[0], 39710);
        Assert.AreEqual(1500, ownAzalea.Attack, "A-Sky Striker Ace keeps full ATK");
        var oppRaye = FindMZone(board.Players[1], 26077387);
        Assert.AreEqual(0, oppRaye.Attack, "non-A-Sky Striker Ace Female loses 1500 ATK");
        Assert.AreEqual(0x1, oppRaye.Position & 0x1, "opp Female forced to Attack Position");
        Assert.IsTrue(HasHit(hits, "duel:39711:expose", out _), "End Phase expose event fired");
    }

    [Test]
    public static void C39712_Camellia_NormalSummonTrigger_And_DeckSS()
    {
        string lua = @"
Debug.AddCard(39712,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(39710,0,0,LOCATION_HAND,1,POS_FACEDOWN)
Debug.AddCard(39714,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(26077387,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
";
        bool summoned = false;
        var (board, hits) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!summoned && p.Summonable.Count > 0)
                {
                    int idx = 0;
                    for (int k = 0; k < p.Summonable.Count; k++) if (p.Summonable[k].Code == 39710) { idx = k; break; }
                    summoned = true;
                    return p.Summon(idx);
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int act = FindAct(p, 39712);
                return act >= 0 ? p.Chain(act) : p.Pass();
            }
            return DefaultSelect(p);
        });
        Assert.IsNotNull(FindMZone(board.Players[0], 39712), "Camellia SS from hand");
        Assert.IsNotNull(FindMZone(board.Players[0], 39714), "Camellia SS 39714 from Deck");
        Assert.AreEqual(0, FindMZone(board.Players[1], 26077387).Attack);
        Assert.IsTrue(HasHit(hits, "duel:39712:caress", out _));
    }

    [Test]
    public static void C39713_ARaye_QuickSS_GenderBranches()
    {
        foreach (var (oppCode, expectedTrigger) in new[] { (26077387, "duel:39713:raye_service_f"), (39650, "duel:39713:raye_service_p") })
        {
            string lua = $@"
Debug.AddCard(39713,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard({oppCode},1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
";
            bool activated = false;
            var (board, hits) = RunScenario(lua, (p, i) =>
            {
                if (p.Kind == OcgPromptKind.IdleCommand)
                {
                    int act = FindAct(p, 39713);
                    if (act >= 0 && !activated) { activated = true; return p.Activate(act); }
                    return null;
                }
                return DefaultSelect(p);
            });
            Assert.IsNotNull(FindMZone(board.Players[0], 39713), "A-Raye SS from GY");
            Assert.IsTrue(HasHit(hits, expectedTrigger, out var h), "expected " + expectedTrigger);
            Assert.AreEqual(oppCode, h.FirstTarget);
        }
    }

    [Test]
    public static void C39714_ARoze_PersistentEraToken139714()
    {
        string lua = @"
Debug.AddCard(39714,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(26077387,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(63288573,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
";
        bool spawned = false;
        bool linked = false;
        var (board, hits) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int act = FindAct(p, 39714);
                if (act >= 0 && !spawned) { spawned = true; return p.Activate(act); }
                int sp = FindSp(p, 63288573);
                if (sp >= 0 && spawned && !linked) { linked = true; return p.SpSummon(sp); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectUnselect)
            {
                if (p.Finishable && p.Cards.Count == 0) return p.Finish();
                int idx = FindCard(p, 139714);
                return p.Pick(idx >= 0 ? idx : 0);
            }
            if (p.Kind == OcgPromptKind.SelectCard)
            {
                int idx = FindCard(p, 139714);
                return p.Select(new[] { idx >= 0 ? idx : 0 });
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return DefaultSelect(p);
        });
        Assert.IsTrue(HasHit(hits, "duel:39714:roze_birth", out _));
        Assert.IsNotNull(FindMZone(board.Players[0], 63288573), "Kagari Link Summoned using 139714 ERA Token");
        Assert.IsTrue(board.Players[0].Grave.Any(c => c.Code == 139714), "139714 persists in GY as an ERA Token");
    }

    [Test]
    public static void C39716_Spectra_RequiresStrictly3OpenSTZones()
    {
        string lua2 = @"
Debug.AddCard(39716,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(39710,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39715,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(63288573,0,0,LOCATION_EXTRA,1,POS_FACEDOWN)
Debug.AddCard(90673288,0,0,LOCATION_EXTRA,2,POS_FACEDOWN)
Debug.AddCard(8491308,0,0,LOCATION_EXTRA,3,POS_FACEDOWN)
Debug.AddCard(99811,0,0,LOCATION_SZONE,0,POS_FACEDOWN)
Debug.AddCard(99812,0,0,LOCATION_SZONE,1,POS_FACEDOWN)
Debug.AddCard(99813,0,0,LOCATION_SZONE,2,POS_FACEDOWN)
";
        bool saw39716Chain = false;
        RunScenario(lua2, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int sp = FindSp(p, 39716);
                if (sp >= 0) return p.SpSummon(sp);
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                if (FindAct(p, 39716) >= 0) saw39716Chain = true;
                return p.Pass();
            }
            return DefaultSelect(p);
        });
        Assert.IsFalse(saw39716Chain, "39716 must not activate when fewer than 3 S/T zones are open");

        string lua3 = @"
Debug.AddCard(39716,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(39710,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39715,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(63288573,0,0,LOCATION_EXTRA,1,POS_FACEDOWN)
Debug.AddCard(90673288,0,0,LOCATION_EXTRA,2,POS_FACEDOWN)
Debug.AddCard(8491308,0,0,LOCATION_EXTRA,3,POS_FACEDOWN)
";
        bool ended = false;
        var (board, hits) = RunScenario(lua3, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int sp = FindSp(p, 39716);
                if (sp >= 0) return p.SpSummon(sp);
                if (!ended) { ended = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int act = FindAct(p, 39716);
                return act >= 0 ? p.Chain(act) : p.Pass();
            }
            return DefaultSelect(p);
        });
        var spCard = FindMZone(board.Players[0], 39716);
        Assert.IsNotNull(spCard);
        Assert.AreEqual(3000, spCard.Attack, "1500 base + 3*500 equipped Females = 3000");
        Assert.IsTrue(HasHit(hits, "duel:39716:living_parts", out var lpHit), "End Phase living_parts fired");
        Assert.AreEqual(3, lpHit.TargetCount, "all 3 equipped Females sent in living_parts");
    }

    [Test]
    public static void C99811_HallucinogenicBlast_AllAzalea_NoOPT()
    {
        string lua = @"
Debug.AddCard(98462037,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(99811,0,0,LOCATION_SZONE,0,POS_FACEUP)
Debug.AddCard(39712,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39713,0,0,LOCATION_DECK,1,POS_FACEDOWN)
Debug.AddCard(26077387,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(37351133,1,1,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
";
        int blastCount = 0;
        var (board, hits) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int act = FindAct(p, 99811);
                if (act >= 0 && blastCount < 2) { blastCount++; return p.Activate(act); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return DefaultSelect(p);
        });
        Assert.AreEqual(2, blastCount, "99811 has no OPT and works with OCG Azalea 98462037");
        Assert.IsNull(FindMZone(board.Players[1], 26077387));
        Assert.IsNull(FindMZone(board.Players[1], 37351133));
        Assert.IsTrue(HasHit(hits, "duel:99811:orgasm_laser", out _));
    }

    [Test]
    public static void C99813_EagleTorture_HandActivate_And_SetcodeUnification()
    {
        string lua = @"
Debug.AddCard(63166095,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(99810,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39710,0,0,LOCATION_HAND,1,POS_FACEDOWN)
Debug.AddCard(99813,0,0,LOCATION_HAND,2,POS_FACEDOWN)
Debug.AddCard(26077387,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
";
        bool engaged = false, equipped = false, ended = false;
        var (board, hits) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!engaged)
                {
                    int act = FindAct(p, 63166095);
                    if (act >= 0) { engaged = true; return p.Activate(act); }
                }
                int sp = FindSp(p, 39710);
                if (sp >= 0) return p.SpSummon(sp);
                if (!equipped)
                {
                    int act = FindAct(p, 99813);
                    if (act >= 0) { equipped = true; return p.Activate(act); }
                }
                if (!ended) { ended = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return DefaultSelect(p);
        });
        Assert.IsTrue(engaged && board.Players[0].Hand.Any(c => c.Code == 99810), "OCG Engage searched ERA 99810");
        Assert.IsTrue(equipped, "99813 activated from hand while controlling A-Sky Striker Ace");
        Assert.IsTrue(board.Players[0].SZone.Any(c => c != null && c.Code == 99813), "99813 stayed equipped in S/T Zone");
        Assert.IsTrue(HasHit(hits, "duel:99813:shibari", out _), "End Phase shibari event fired");
    }

    [Test]
    public static void Link1_PilotInheritance_HornetDefaultRaye_And_RozeChainToShizuku()
    {
        string luaHornet = @"
Debug.AddCard(52340444,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(63288573,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
";
        bool played = false;
        var (bHornet, _) = RunScenario(luaHornet, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!played)
                {
                    int act = FindAct(p, 52340444);
                    if (act >= 0) { played = true; return p.Activate(act); }
                }
                int sp = FindSp(p, 63288573);
                if (sp >= 0) return p.SpSummon(sp);
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return DefaultSelect(p);
        });
        var kagariHornet = FindMZone(bHornet.Players[0], 63288573);
        Assert.IsNotNull(kagariHornet);
        Assert.AreEqual(63288573u, kagariHornet.CurrentCode, "Hornet Drones Token has no character -> Kagari defaults to Raye");

        string luaRoze = @"
Debug.AddCard(37351133,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(63288573,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(90673288,0,0,LOCATION_EXTRA,1,POS_FACEDOWN)
";
        bool madeKagari = false;
        var (bRoze, _) = RunScenario(luaRoze, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!madeKagari)
                {
                    int sp = FindSp(p, 63288573);
                    if (sp >= 0) { madeKagari = true; return p.SpSummon(sp); }
                }
                int sp2 = FindSp(p, 90673288);
                if (sp2 >= 0) return p.SpSummon(sp2);
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return DefaultSelect(p);
        });
        var shizuku = FindMZone(bRoze.Players[0], 90673288);
        Assert.IsNotNull(shizuku, "Shizuku Link Summoned from Kagari(Roze)");
        Assert.AreEqual(37351133u, shizuku.CurrentCode, "Shizuku chained Roze pilot from Kagari(Roze)");
    }

    [Test]
    public static void Zeke_InheritsFirstFemaleCharacterOnly()
    {
        // Raye (26077387) + Azalea (39710) -> Zeke inherits only the 1st eligible Female character (Raye, CurrentCode == 26077387)
        string lua = @"
Debug.AddCard(26077387,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39710,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(75147529,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
";
        var (board, _) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int sp = FindSp(p, 75147529);
                if (sp >= 0) return p.SpSummon(sp);
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            if (p.Kind == OcgPromptKind.EffectYesNo) return p.No();
            return DefaultSelect(p);
        });
        var zeke = FindMZone(board.Players[0], 75147529);
        Assert.IsNotNull(zeke, "Zeke Link Summoned");
        Assert.AreEqual(26077387u, zeke.CurrentCode, "Zeke inherited first eligible Female material (Raye) and disregarded the 2nd");
    }

    [Test]
    public static void C59500_SkyStrikerSlaveZero_LinkSummon_SearchEraTrap_And_DestroyReplace()
    {
        string lua = @"
Debug.AddCard(26077387,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(37351133,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(59500,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(99810,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(53129443,0,0,LOCATION_HAND,0,POS_FACEDOWN)
";
        bool holed = false;
        var (board, hits) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int sp = FindSp(p, 59500);
                if (sp >= 0) return p.SpSummon(sp);
                int dh = FindAct(p, 53129443);
                if (dh >= 0 && !holed) { holed = true; return p.Activate(dh); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int act = FindAct(p, 59500);
                return act >= 0 ? p.Chain(act) : p.Pass();
            }
            return DefaultSelect(p);
        });
        Assert.IsNotNull(FindMZone(board.Players[0], 59500), "59500 survived Dark Hole via destroy replace");
        Assert.IsTrue(board.Players[0].Hand.Any(c => c.Code == 99810), "59500 searched ERA Trap 99810");
        Assert.AreEqual(9500, board.Players[0].LP, "P0 gained 1500 LP");
        Assert.AreEqual(9500, board.Players[1].LP, "P1 gained 1500 LP");
        Assert.IsTrue(HasHit(hits, "duel:59500:zero_torture", out var zt));
        Assert.AreEqual(2, zt.TargetCount, "59500 zero_torture sends both Raye and Roze");
    }

    [Test]
    public static void C59500_SkyStrikerSlaveZero_BattleDamageEmitsZeroBattle()
    {
        string lua = @"
Debug.AddCard(59500,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(26077387,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
";
        bool battled = false;
        var (_, hits) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!battled) { battled = true; return p.BattlePhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (p.Attackers.Count > 0) return p.Attack(0);
                return p.Main2();
            }
            if (p.Kind == OcgPromptKind.EffectYesNo) return p.Yes();
            return DefaultSelect(p);
        });
        Assert.IsTrue(HasHit(hits, "duel:59500:zero_battle", out var zb), "59500 battle damage emitted zero_battle");
        Assert.AreEqual(1500, zb.Counters, "zero_battle passes battle damage taken");
        Assert.AreEqual(2, zb.TargetCount, "zero_battle sends both Raye and Roze");
    }

    [Test]
    public static void C12001_HayateRoze_LinkSummon_DirectAttack_And_SendExtra()
    {
        string lua = @"
Debug.AddCard(37351133,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(12001,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(63288573,0,0,LOCATION_EXTRA,1,POS_FACEDOWN)
Debug.AddCard(26077387,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
";
        bool battled = false;
        var (board, _) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int sp = FindSp(p, 12001);
                if (sp >= 0) return p.SpSummon(sp);
                if (!battled) { battled = true; return p.BattlePhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (p.Attackers.Count > 0) return p.Attack(0);
                return p.Main2();
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int act = FindAct(p, 12001);
                return act >= 0 ? p.Chain(act) : p.Pass();
            }
            if (p.Kind == OcgPromptKind.SelectCard)
            {
                int idx = FindCard(p, 63288573);
                return p.Select(new[] { idx >= 0 ? idx : 0 });
            }
            if (p.Kind == OcgPromptKind.YesNo || p.Kind == OcgPromptKind.EffectYesNo) return p.Yes();
            return DefaultSelect(p);
        });
        Assert.IsNotNull(FindMZone(board.Players[0], 12001), "12001 Link Summoned from Roze");
        Assert.AreEqual(6500, board.Players[1].LP, "12001 attacked directly for 1500");
        Assert.IsTrue(board.Players[0].Grave.Any(c => c.Code == 63288573), "12001 sent Sky Striker from Extra Deck to GY");
    }

    [Test]
    public static void C39823_SSARayeZin_BattleImmunityVsEra()
    {
        string lua = @"
Debug.AddCard(39710,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39823,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
";
        bool battled = false;
        var (board, _) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!battled) { battled = true; return p.BattlePhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (p.Attackers.Count > 0) return p.Attack(0);
                return p.Main2();
            }
            return DefaultSelect(p);
        });
        Assert.IsNotNull(FindMZone(board.Players[1], 39823), "39823 survived battle with E.R.A monster 39710 (1500 vs 1500)");
    }

    [Test]
    public static void EraASkyStriker_PresetDeckPlayout()
    {
        Init();
        string root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        var era = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(root, "Mods", "OcgScriptsEra", "Presets", "Decks", "ERAOCG", "EraASkyStriker.json")));
        var main = new List<uint>();
        var extra = new List<uint>();
        foreach (var x in (Newtonsoft.Json.Linq.JArray)era["main"])
        {
            uint id = (uint)x["id"]; int n = (int)x["copies"];
            Assert.IsTrue(OcgDuelHost.Supports(id), "Unsupported main card: " + id);
            for (int i = 0; i < n; i++) main.Add(id);
        }
        foreach (var x in (Newtonsoft.Json.Linq.JArray)era["extra"])
        {
            uint id = (uint)x["id"]; int n = (int)x["copies"];
            Assert.IsTrue(OcgDuelHost.Supports(id), "Unsupported extra card: " + id);
            for (int i = 0; i < n; i++) extra.Add(id);
        }
        EraCatalogChecks.CheckMainDeck(main.Count, "EraASkyStriker");
        Assert.AreEqual(15, extra.Count, "15 extra");
        var all = new List<uint>(main); all.AddRange(extra);
        var genders = OcgDuelHost.GenderTable(all, null);
        using (var host = new OcgDuelHost(77, new[] { main.ToArray(), main.ToArray() }, new[] { extra.ToArray(), extra.ToArray() }, 0, true, true, genders: genders))
        {
            host.Level[0] = OcgBotLevel.Simple;
            host.Level[1] = OcgBotLevel.Simple;
            for (int i = 0; i < 200 && !host.Finished; i++) host.Step();
            Assert.IsNull(host.Error, "host error: " + host.Error);
        }
        Assert.IsEmpty(scriptErrors, string.Join("\n", scriptErrors));
    }
}
