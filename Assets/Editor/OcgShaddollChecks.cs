using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using MistEra.Duels;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

// Per-card automated tests for:
// - ERAOCG 25.EraShadDOLL (59530, 59532, 59533, 59535, 79530, 79531, 179530)
// - ERAOCG Original Shaddoll (11830 Daishaddoll Winda, 41833 Shaddoll Wendigo)
// - D1 female-duelist gate vs dummy, D2 mind-alteration & recovery helpers, D3 permission-scaled search via EraSource
// - StageNotify AP polarity checks + EraShadDOLL preset deck playout
public static class OcgShaddollChecks
{
    struct TriggerHit
    {
        public string Id;
        public int Seat;
        public int Doer;
        public int Counters;
        public int TargetCount;
        public int FirstTarget;
        public int Frame;
    }

    static readonly List<string> scriptErrors = new List<string>();
    static int serial;

    static void Init()
    {
        string projectRoot = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        string data = Path.Combine(projectRoot, "Data");
        OcgLibrary.InitializeDefault(data);
        string ocgCards = Directory.Exists(Path.Combine(projectRoot, "Mods", "OcgScripts", "Cards", "OCG"))
            ? Path.Combine(projectRoot, "Mods", "OcgScripts", "Cards", "OCG")
            : Path.Combine(data, "Cards", "OCG");
        string eraCards = Directory.Exists(Path.Combine(projectRoot, "Mods", "OcgScriptsEra", "Cards", "ERAOCG_nsfw"))
            ? Path.Combine(projectRoot, "Mods", "OcgScriptsEra", "Cards", "ERAOCG_nsfw")
            : Path.Combine(data, "Cards", "ERAOCG_nsfw");
        string origCards = Directory.Exists(Path.Combine(projectRoot, "Mods", "OcgScriptsEra", "Cards", "ERAOCG_original"))
            ? Path.Combine(projectRoot, "Mods", "OcgScriptsEra", "Cards", "ERAOCG_original")
            : Path.Combine(data, "Cards", "ERAOCG_original");
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(ocgCards, "Generic.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(ocgCards, "Shaddoll.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraCards, "EraShadDOLL.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(origCards, "EraOriginalShaddoll.json")));
        OcgLibrary.ScriptError -= OnScriptError;
        OcgLibrary.ScriptError += OnScriptError;
        scriptErrors.Clear();
    }

    static void OnScriptError(IntPtr duel, string text) { lock (scriptErrors) scriptErrors.Add(text); }

    static string WrapScenario(string bodyLua, int oppDuelistCode = 100069, int oppDuelistGender = 1, string postReloadLua = null)
    {
        var sb = new System.Text.StringBuilder("EraGenderTable={");
        int[] females = {
            94977269, 20366274, 32467459, 50907446, 74009824, 74822425, 86938484,
            8852158, 51023024, 97518132,
            59530, 59532, 59533, 59535, 179530, 11830, 41833,
            14558127
        };
        int[] males = { 58016954, 95401059 };
        foreach (int id in females) sb.Append('[').Append(id).Append("]=1,");
        foreach (int id in males) sb.Append('[').Append(id).Append("]=2,");
        if (oppDuelistCode > 0 && oppDuelistGender > 0)
            sb.Append('[').Append(oppDuelistCode).Append("]=").Append(oppDuelistGender).Append(',');
        sb.Append("}\nEraCardTable={[59530]=true,[59532]=true,[59533]=true,[59535]=true,[79530]=true,[79531]=true,[179530]=true,}\n");
        sb.Append("EraCharacterTable={");
        foreach (int id in OcgLibrary.AllCharacterCardIds()) sb.Append('[').Append(id).Append("]=true,");
        sb.Append("}\nEraDuelistCode={[0]=100068,[1]=").Append(oppDuelistCode).Append("}\n");
        sb.Append("Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)\n");
        sb.Append("Debug.SetPlayerInfo(0,8000,0,0)\n");
        sb.Append("Debug.SetPlayerInfo(1,8000,0,0)\n");
        sb.Append(bodyLua);
        sb.Append("\nDebug.ReloadFieldEnd()\n");
        if (!string.IsNullOrEmpty(postReloadLua)) sb.Append(postReloadLua).Append('\n');
        return sb.ToString();
    }

    static (OcgBoard board, List<TriggerHit> hits) RunScenario(
        string bodyLua,
        Func<OcgPrompt, int, OcgReply?> decide,
        int oppDuelistCode = 100069,
        int oppDuelistGender = 1,
        Func<string, int, uint, int> eraSource = null,
        int maxSteps = 200,
        uint seed = 0,
        string postReloadLua = null)
    {
        Init();
        string name = "ocgshaddollchecks_" + System.Threading.Interlocked.Increment(ref serial) + ".lua";
        OcgLibrary.SetVirtualScript(name, WrapScenario(bodyLua, oppDuelistCode, oppDuelistGender, postReloadLua));
        var hits = new List<TriggerHit>();
        var board = new OcgBoard();
        using (var duel = OcgDuel.Create(seed == 0 ? 9000 + (uint)serial : seed))
        {
            duel.EraSource = eraSource;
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
                        int tc = vals.Count > 2 ? vals[2] : 0;
                        hits.Add(new TriggerHit
                        {
                            Id = text,
                            Seat = player,
                            Doer = vals.Count > 0 ? vals[0] : 0,
                            Counters = vals.Count > 1 ? vals[1] : 0,
                            TargetCount = tc,
                            FirstTarget = vals.Count > 4 ? vals[4] : 0,
                            Frame = vals.Count == 4 + tc * 2 ? vals[3 + tc * 2] : 0,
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
        Assert.IsEmpty(scriptErrors, "Lua errors: " + string.Join(" | ", scriptErrors));
        foreach (var h in hits)
        {
            if (h.Id.StartsWith("duel:0:")) continue;
            EraEventChecks.AssertDuelNotifyMatchesComPolarity(h.Id, h.Doer, h.FirstTarget);
        }
        return (board, hits);
    }

    static int FindAct(OcgPrompt p, uint code)
    {
        for (int i = 0; i < p.Activatable.Count; i++)
            if (p.Activatable[i].Card.Code == code) return i;
        return -1;
    }

    static int FindSp(OcgPrompt p, uint code)
    {
        for (int i = 0; i < p.SpSummonable.Count; i++)
            if (p.SpSummonable[i].Code == code) return i;
        return -1;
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
        if (p.Kind == OcgPromptKind.Option || p.Kind == OcgPromptKind.AnnounceNumber) return p.Choose(0);
        if (p.Kind == OcgPromptKind.SelectChain) return p.Activatable.Count > 0 ? p.Chain(0) : p.Pass();
        return p.Pass();
    }

    [Test]
    public static void AllEraShaddollAndOriginalScriptsSupported()
    {
        Init();
        foreach (uint code in new uint[] { 59530, 59532, 59533, 59535, 79530, 79531, 11830, 41833 })
            Assert.IsTrue(OcgDuelHost.Supports(code), "Core must support card " + code);
    }

    [Test]
    public static void Card59530_Midrash_AttackBounce_DamageEvent_ResetEvent_AndDummyGate()
    {
        // Against female duelist: attack declares bounce, battle damage fires duel:59530:doll, ③ fires duel:59530:reset
        bool attacked = false;
        var (board, hits) = RunScenario(@"
Debug.AddCard(59530,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(30328508,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
", (p, step) =>
        {
            if (p.Player != 0) return null;
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!attacked && p.CanBattlePhase) return p.BattlePhase();
                int act = FindAct(p, 59530);
                if (act >= 0) return p.Activate(act);
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (p.Attackers.Count > 0) { attacked = true; return p.Attack(0); }
                int act = FindAct(p, 59530);
                if (act >= 0) return p.Activate(act);
                return p.Main2();
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                // Only chain the attack-declaration bounce (description 0), not ③ banish (description 1)
                for (int i = 0; i < p.Activatable.Count; i++)
                    if (p.Activatable[i].Card.Code == 59530 && (p.Activatable[i].Description & 0xf) == 0)
                        return p.Chain(i);
                return p.Pass();
            }
            return DefaultSelect(p);
        });
        Assert.IsTrue(hits.Any(h => h.Id == "duel:59530:doll" && h.Counters == 1850), "Midrash direct attack after bounce must fire doll trigger");
        Assert.IsTrue(hits.Any(h => h.Id == "duel:59530:reset"), "Midrash ③ banish must fire reset trigger");
        Assert.IsTrue(board.Players[0].Removed.Any(c => c.Code == 59530), "Midrash should be banished by ③");
        Assert.AreEqual(8000 - 1850, board.Players[1].LP, "Opponent should take 1850 direct damage after bounce");

        // Against dummy (oppDuelistCode = 0): ③ cannot activate and battle damage does not fire doll trigger
        bool sawResetAgainstDummy = false;
        var (_, dummyHits) = RunScenario(@"
Debug.AddCard(59530,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
", (p, step) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (FindAct(p, 59530) >= 0) sawResetAgainstDummy = true;
                if (p.CanBattlePhase) return p.BattlePhase();
                return p.EndPhase();
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (FindAct(p, 59530) >= 0) sawResetAgainstDummy = true;
                if (p.Attackers.Count > 0) return p.Attack(0);
                return p.EndPhase();
            }
            return DefaultSelect(p);
        }, oppDuelistCode: 0, oppDuelistGender: 0);
        Assert.IsFalse(sawResetAgainstDummy, "Midrash ③ must be inactive against dummy (D1)");
        Assert.IsFalse(dummyHits.Any(h => h.Id == "duel:59530:doll"), "Midrash ②b torment must be inactive against dummy (D1)");
    }

    [Test]
    public static void Card59532_Construct_BattlePhaseBoost_Piercing_AndTorment()
    {
        var (board, hits) = RunScenario(@"
Debug.AddCard(59532,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(30328508,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(4939890,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(3717252,0,0,LOCATION_REMOVED,0,POS_FACEUP)
Debug.AddCard(4939890,1,1,LOCATION_MZONE,0,POS_FACEUP_DEFENSE)
", (p, step) =>
        {
            if (p.Player != 0) return null;
            if (p.Kind == OcgPromptKind.IdleCommand)
                return p.CanBattlePhase ? p.BattlePhase() : (OcgReply?)null;
            if (p.Kind == OcgPromptKind.BattleCommand)
                return p.Attackers.Count > 0 ? p.Attack(0) : (OcgReply?)null;
            return DefaultSelect(p);
        });
        // 3 Shaddoll monsters in GY/Banished -> 1500 ATK vs 200 DEF -> 1300 piercing damage
        Assert.AreEqual(8000 - 1300, board.Players[1].LP, "Construct should gain 1500 ATK in BP and inflict 1300 piercing");
        Assert.IsTrue(hits.Any(h => h.Id == "duel:59532:torment" && h.Counters == 1300), "Construct ④ must fire torment trigger with damage");
    }

    [Test]
    public static void Card59533_Wendigo_PermissionScaledSearch_AndDummyGate()
    {
        // With 6 permissions -> search up to 2 distinct E.R.A cards
        var (board6, _) = RunScenario(@"
Debug.AddCard(59533,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(79530,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(79531,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(79531,0,0,LOCATION_DECK,0,POS_FACEDOWN)
", (p, step) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int act = FindAct(p, 59533);
                if (act >= 0) return p.Activate(act);
                return p.EndPhase();
            }
            if (p.Kind == OcgPromptKind.SelectUnselect)
                return p.Cards.Count > 0 ? p.Pick(0) : p.Finish();
            if (p.Kind == OcgPromptKind.SelectCard)
                return p.Select(Enumerable.Range(0, Math.Min(p.Max, p.Cards.Count)).ToList());
            return DefaultSelect(p);
        }, eraSource: (key, pl, code) => key == "opp_permission_count" ? 6 : 0);
        Assert.IsTrue(board6.Players[0].Grave.Any(c => c.Code == 59533), "Wendigo should be sent from Extra Deck to GY");
        Assert.AreEqual(2, board6.Players[0].Hand.Count, "6 permissions should allow searching 2 distinct E.R.A cards");

        // With 2 permissions (< 3) -> cannot activate ①
        bool canActivateWith2 = false;
        RunScenario(@"
Debug.AddCard(59533,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(79530,0,0,LOCATION_DECK,0,POS_FACEDOWN)
", (p, step) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (FindAct(p, 59533) >= 0) canActivateWith2 = true;
                return p.EndPhase();
            }
            return DefaultSelect(p);
        }, eraSource: (key, pl, code) => key == "opp_permission_count" ? 2 : 0);
        Assert.IsFalse(canActivateWith2, "Wendigo ① must require at least 3 permissions (D3)");
    }

    [Test]
    public static void Card59535_Vestarna_AttackAll_FlameEvent_AndHealEvent()
    {
        bool attacked = false;
        var (board, hits) = RunScenario(@"
Debug.AddCard(59535,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(30328508,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(4939890,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(4939890,1,1,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
", (p, step) =>
        {
            if (p.Player != 0) return null;
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!attacked && p.CanBattlePhase) return p.BattlePhase();
                int act = FindAct(p, 59535);
                if (act >= 0) return p.Activate(act);
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (p.Attackers.Count > 0) { attacked = true; return p.Attack(0); }
                int act = FindAct(p, 59535);
                if (act >= 0) return p.Activate(act);
                return p.Main2();
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return DefaultSelect(p);
        });
        // Base 1850 + 2 distinct Shaddolls (59535 + 30328508) * 200 = 2250 ATK vs two 800 ATK Hedgehogs -> 2900 total damage
        Assert.AreEqual(8000 - 2900, board.Players[1].LP, "Vestarna should attack both Hedgehogs for 2900 total damage");
        Assert.AreEqual(2, hits.Count(h => h.Id == "duel:59535:flame"), "Vestarna should fire flame trigger on each battle damage");
        Assert.IsTrue(hits.Any(h => h.Id == "duel:59535:heal"), "Vestarna ③ should fire heal trigger");
        Assert.IsTrue(board.Players[0].Removed.Any(c => c.Code == 59535), "Vestarna should be banished by ③");
    }

    [Test]
    public static void PulsateCaptiveRollsAreIndependentAndCapped()
    {
        TriggerHit[] Reactions(uint seed, int initial)
        {
            var (_, hits) = RunScenario(@"
Debug.AddCard(79530,0,0,LOCATION_SZONE,5,POS_FACEUP)
Debug.AddCard(14558127,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(14558127,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(95401059,1,1,LOCATION_DECK,0,POS_FACEDOWN)
", (p, step) => p.Player != 0 ? (OcgReply?)null :
                p.Kind == OcgPromptKind.IdleCommand ? p.EndPhase() : DefaultSelect(p),
                seed: seed, postReloadLua: initial == 0 ? null :
                    $"Duel.GetFieldCard(0,LOCATION_FZONE,0):AddCounter(COUNTER_MAGIC_STONE,{initial})");
            var reactions = hits.Where(h => h.Id == "duel:79530:reaction").ToArray();
            Assert.AreEqual(2, reactions.Length);
            int count = initial;
            foreach (var h in reactions)
            {
                Assert.AreEqual(1, h.TargetCount);
                Assert.AreEqual(14558127, h.FirstTarget);
                Assert.IsTrue(h.Frame == 1 || h.Frame == 3);
                if (h.Frame == 3) count++;
                Assert.LessOrEqual(count, 30);
                Assert.AreEqual(count, h.Counters);
            }
            return reactions;
        }
        for (uint seed = 79530; seed < 79562; seed++)
        {
            var hits = Reactions(seed, 0);
            if (hits[0].Frame == hits[1].Frame) continue;
            Assert.IsTrue(Reactions(seed, 30).All(h => h.Frame == 1 && h.Counters == 30));
            return;
        }
        Assert.Fail("No deterministic duel produced one gain and one miss for the two captives.");
    }

    [Test]
    public static void Card79530_Pulsate_EnslaveFemale_Counters_Steal_AndReaction()
    {
        var (board, hits) = RunScenario(@"
Debug.AddCard(79530,0,0,LOCATION_SZONE,5,POS_FACEUP)
Debug.AddCard(14558127,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(95401059,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(14558127,1,1,LOCATION_GRAVE,0,POS_FACEUP)
", (p, step) =>
        {
            if (p.Player != 0) return null;
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int act = FindAct(p, 79530);
                if (act >= 0) return p.Activate(act);
                return p.EndPhase();
            }
            return DefaultSelect(p);
        }, postReloadLua: "local fc=Duel.GetFieldCard(0,LOCATION_FZONE,0); if fc then fc:AddCounter(COUNTER_MAGIC_STONE,3) end");
        Assert.IsTrue(board.Players[0].MZone.Count(c => c != null && c.CurrentCode == 179530) >= 2, "Pulsate should rename existing female and stolen GY female to 179530");
        Assert.IsTrue(hits.Any(h => h.Id == "duel:79530:pulsate"), "Pulsate ③ steal must fire pulsate trigger");
        Assert.IsTrue(hits.Any(h => h.Id == "duel:79530:reaction"), "Pulsate End Phase must fire reaction trigger");
    }

    [Test]
    public static void Card79531_EraShaddollFusion_ExtraDeckMaterial()
    {
        var (board, _) = RunScenario(@"
Debug.AddCard(79531,0,0,LOCATION_SZONE,0,POS_FACEUP)
Debug.AddCard(30328508,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(51023024,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(59530,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(59533,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
", (p, step) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int act = FindAct(p, 79531);
                if (act >= 0) return p.Activate(act);
                return p.EndPhase();
            }
            return DefaultSelect(p);
        });
        Assert.IsTrue(board.Players[0].MZone.Any(c => c != null && (c.Code == 59530 || c.Code == 59533)), "79531 should Fusion Summon using Extra Deck ShadDOLL material");
    }

    [Test]
    public static void Card11830_DaishaddollWinda_And_Card41833_ShaddollWendigo()
    {
        var (board, _) = RunScenario(@"
Debug.AddCard(11830,0,0,LOCATION_MZONE,0,POS_FACEDOWN_DEFENSE)
Debug.AddCard(51023024,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(44394295,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(41833,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
", (p, step) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (p.Repositionable.Count > 0) return p.Reposition(0);
                int sp = FindSp(p, 41833);
                if (sp >= 0) return p.SpSummon(sp);
                return p.EndPhase();
            }
            return DefaultSelect(p);
        });
        Assert.IsTrue(board.Players[0].MZone.Any(c => c != null && c.Code == 41833), "41833 should Link Summon using face-down Shaddoll");
        Assert.IsTrue(board.Players[0].SZone.Any(c => c != null && c.Code == 44394295), "41833 ① should Set Shaddoll Fusion from Deck");
    }

    [Test]
    public static void EraShadDOLL_PresetDeck_BotPlayout()
    {
        Init();
        var catalog = DuelCatalog.Current;
        var deck = catalog.FromJson(File.ReadAllText(DeckCatalog.FindPreset(DuelCatalog.PresetRoot, "EraShadDOLL.json")));
        var main = new List<uint>();
        var extra = new List<uint>();
        foreach (var c in deck.data)
        {
            if (c.copies <= 0) continue;
            var target = c.recipe != null ? extra : main;
            for (int i = 0; i < c.copies; i++) target.Add((uint)c.id);
        }
        EraCatalogChecks.CheckMainDeck(main.Count, "EraShadDOLL");
        Assert.LessOrEqual(extra.Count, 15, "EraShadDOLL extra deck");
        Assert.IsTrue(OcgDuelHost.Supports(main.Concat(extra)), "Every card in EraShadDOLL preset must be supported");

        var genders = OcgDuelHost.GenderTable(main.Concat(extra), null);
        genders[OcgDuelHost.DuelistAvatarSeat1] = OcgEraCards.GenderFemale;
        using (var host = new OcgDuelHost(9530, new[] { main.ToArray(), main.ToArray() }, new[] { extra.ToArray(), extra.ToArray() },
            0, true, true, genders: genders, duelistCodes: new[] { OcgDuelHost.DuelistAvatarSeat0, OcgDuelHost.DuelistAvatarSeat1 }))
        {
            host.Duel.EraSource = (key, pl, code) => key == "opp_permission_count" ? 6 : 0;
            host.StageNotified += (id, seat, vals) =>
            {
                int doer = vals != null && vals.Length > 0 ? vals[0] : 0;
                int firstT = vals != null && vals.Length > 4 ? vals[4] : 0;
                EraEventChecks.AssertDuelNotifyMatchesComPolarity(id, doer, firstT);
            };
            host.Step();
            Assert.IsNull(host.Error, "Bot playout error: " + host.Error);
        }
        Assert.IsEmpty(scriptErrors, "Lua errors during playout: " + string.Join(" | ", scriptErrors));
    }

    static readonly Regex JapaneseKana = new Regex(@"[\u3040-\u309F\u30A0-\u30FF]", RegexOptions.Compiled);
    static readonly Regex PlaceholderToken = new Regex(@"\$[A-Za-z0-9_.]+\$", RegexOptions.Compiled);

    static (JObject eventsDoc, JObject locDoc) LoadShaddollEventFiles()
    {
        string projectRoot = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        string dir = Path.Combine(projectRoot, "Mods", "OcgScriptsEra", "Events", "Sex", "EraDuel_nsfw");
        var eventsDoc = JObject.Parse(File.ReadAllText(Path.Combine(dir, "EraShadDOLL_Events.json")));
        var locDoc = JObject.Parse(File.ReadAllText(Path.Combine(dir, "EraShadDOLL_Events_loc.json")));
        return (eventsDoc, locDoc);
    }

    [TestCase("zh-cn")]
    [TestCase("en-us")]
    public static void ShaddollUnblockedNarration_ResetAndHealPreserveAllThreeWaitsAndEffects(string language)
    {
        var (eventsDoc, locDoc) = LoadShaddollEventFiles();
        var byId = eventsDoc["Events"]["list"].ToDictionary(e => (string)e["ID"]);
        var loc = locDoc["Dictionary"]["Entries"][language].ToObject<Dictionary<string, string>>();

        // 59530_reset (JP 59530 L318-326): 3 PRINTFORMW entries + MindAlterCalmAndReduceBadwill
        var resetNodes = byId["EraDuel_59530_reset"]["events"].ToDictionary(n => (string)n["label"]);
        Assert.AreEqual("ed_59530_reset_L318", (string)resetNodes["start"]["line"]);
        Assert.AreEqual("L322", (string)resetNodes["start"]["nextEntryLabel"]);
        Assert.AreEqual("ed_59530_reset_L322", (string)resetNodes["L322"]["line"]);
        Assert.AreEqual("L325", (string)resetNodes["L322"]["nextEntryLabel"]);
        Assert.AreEqual("ed_59530_reset_L325", (string)resetNodes["L325"]["line"]);
        Assert.AreEqual("completed", (string)resetNodes["L325"]["nextEntryLabel"]);
        var resetResults = resetNodes["L325"]["Results"];
        Assert.AreEqual("MindAlterCalmAndReduceBadwill", (string)resetResults[0]["Type"]);
        CollectionAssert.AreEqual(new[] { "receiver", "owner", "50" }, resetResults[0]["arguments"].Values<string>());
        Assert.AreEqual("FlushMessageAll", (string)resetResults[1]["Type"]);
        Assert.AreEqual("EventEnd", (string)resetNodes["completed"]["options"][0]["Results"][0]["Type"]);

        Assert.AreEqual(3, loc["ed_59530_reset_L318"].Split('\n').Length, "L318-320 must keep 3 lines");
        Assert.AreEqual(3, loc["ed_59530_reset_L322"].Split('\n').Length, "L322-324 dots must keep 3 lines");
        Assert.AreEqual(2, loc["ed_59530_reset_L325"].Split('\n').Length, "L325-326 closing must keep 2 lines");
        StringAssert.Contains("$receiver.firstname$", loc["ed_59530_reset_L318"]);
        StringAssert.Contains("$receiver.firstname$", loc["ed_59530_reset_L325"]);

        // 59535_heal (JP 59535 L271-276): 3 PRINTFORMW entries + RecoverStaminaAndEnergy
        var healNodes = byId["EraDuel_59535_heal"]["events"].ToDictionary(n => (string)n["label"]);
        Assert.AreEqual("ed_59535_heal_L271", (string)healNodes["start"]["line"]);
        Assert.AreEqual("L274", (string)healNodes["start"]["nextEntryLabel"]);
        Assert.AreEqual("ed_59535_heal_L274", (string)healNodes["L274"]["line"]);
        Assert.AreEqual("L275", (string)healNodes["L274"]["nextEntryLabel"]);
        Assert.AreEqual("ed_59535_heal_L275", (string)healNodes["L275"]["line"]);
        Assert.AreEqual("completed", (string)healNodes["L275"]["nextEntryLabel"]);
        var healResults = healNodes["L275"]["Results"];
        Assert.AreEqual("RecoverStaminaAndEnergy", (string)healResults[0]["Type"]);
        CollectionAssert.AreEqual(new[] { "owner", "receiver" }, healResults[0]["arguments"].Values<string>());
        Assert.AreEqual("FlushMessageAll", (string)healResults[1]["Type"]);
        Assert.AreEqual("EventEnd", (string)healNodes["completed"]["options"][0]["Results"][0]["Type"]);

        Assert.AreEqual(2, loc["ed_59535_heal_L271"].Split('\n').Length, "L271-272 must keep 2 lines");
        Assert.AreEqual(1, loc["ed_59535_heal_L274"].Split('\n').Length, "L274 must be 1 line");
        Assert.AreEqual(2, loc["ed_59535_heal_L275"].Split('\n').Length, "L275-276 closing must keep 2 lines");
        StringAssert.Contains("$receiver.firstname$", loc["ed_59535_heal_L271"]);
        StringAssert.Contains("$receiver.firstname$", loc["ed_59535_heal_L274"]);
        StringAssert.Contains("$receiver.firstname$", loc["ed_59535_heal_L275"]);

        if (language == "zh-cn")
        {
            foreach (var key in new[] { "ed_59530_reset_L318", "ed_59530_reset_L322", "ed_59530_reset_L325",
                "ed_59535_heal_L271", "ed_59535_heal_L274", "ed_59535_heal_L275" })
                Assert.IsFalse(JapaneseKana.IsMatch(loc[key]), "zh-cn must not contain kana: " + key);
        }
    }

    [Test]
    public static void ShaddollUnblockedNarration_DamageRoutesAndLocIntegrity()
    {
        var (eventsDoc, locDoc) = LoadShaddollEventFiles();
        var zh = locDoc["Dictionary"]["Entries"]["zh-cn"].ToObject<Dictionary<string, string>>();
        var en = locDoc["Dictionary"]["Entries"]["en-us"].ToObject<Dictionary<string, string>>();
        CollectionAssert.AreEquivalent(zh.Keys, en.Keys, "zh-cn and en-us must have identical key sets");

        var usedKeys = new HashSet<string>();
        foreach (var ev in eventsDoc["Events"]["list"])
        {
            var id = (string)ev["ID"];
            var nodes = ev["events"].ToDictionary(n => (string)n["label"]);
            foreach (var node in ev["events"])
            {
                string line = (string)node["line"];
                if (!string.IsNullOrEmpty(line)) usedKeys.Add(line);
                string question = (string)node["question"];
                if (!string.IsNullOrEmpty(question)) usedKeys.Add(question);
                string next = (string)node["nextEntryLabel"];
                if (!string.IsNullOrEmpty(next))
                    Assert.IsTrue(nodes.ContainsKey(next), $"{id}: missing nextEntryLabel {next}");
                if (node["options"] is JArray opts)
                {
                    foreach (var opt in opts)
                    {
                        string optText = (string)opt["option"];
                        if (!string.IsNullOrEmpty(optText) && optText.StartsWith("ed_"))
                            usedKeys.Add(optText);
                    }
                }
            }

            if (id is "EraDuel_59530_doll" or "EraDuel_59532_torment" or "EraDuel_59535_flame")
            {
                var resolveOpt = nodes["resolve_ap"]["options"][0];
                Assert.AreEqual("damageSegments", (string)resolveOpt["apSegmentCountKey"], id);
                Assert.AreEqual(5, resolveOpt["apSegmentLines"].Count(), id);
                var ap = resolveOpt["apPreviews"].Single();
                Assert.AreEqual("com_sex_eraduel_torture", (string)ap["com"], id);
                Assert.AreEqual("damageSegmentsRepeat", (string)ap["repeatKey"], id);
                Assert.AreEqual(15, (int)ap["repeat"], id);
            }
        }

        CollectionAssert.AreEquivalent(usedKeys, zh.Keys, "Every loc key must be used and every referenced key must exist");
        var allowedTokens = new HashSet<string> { "$receiver.firstname$", "$master.firstname$", "$attacker.firstname$", "$duelCounters$" };
        foreach (var key in zh.Keys)
        {
            Assert.IsFalse(JapaneseKana.IsMatch(zh[key]), "Japanese kana found in zh-cn key " + key);
            foreach (Match m in PlaceholderToken.Matches(zh[key]))
                Assert.IsTrue(allowedTokens.Contains(m.Value), $"Unexpected zh-cn placeholder {m.Value} on {key}");
            foreach (Match m in PlaceholderToken.Matches(en[key]))
                Assert.IsTrue(allowedTokens.Contains(m.Value), $"Unexpected en-us placeholder {m.Value} on {key}");
        }
    }

    [Test]
    public static void Pulsate79530_MeshachrerConditionalCounterAndStolenAttackerFrame()
    {
        // Meshachrer counter gain is gated by replay-safe Era.Get("pulsate_meshachrer_counter", tp, 32467459).
        var (boardNo, hitsNo) = RunScenario(@"
Debug.AddCard(79530,0,0,LOCATION_SZONE,5,POS_FACEUP)
Debug.AddCard(32467459,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(95401059,1,1,LOCATION_DECK,0,POS_FACEDOWN)
", (p, step) => p.Kind == OcgPromptKind.IdleCommand ? p.EndPhase() : DefaultSelect(p),
            eraSource: (key, pl, code) => key == "pulsate_meshachrer_counter" ? 0 : 0);
        var reactNo = hitsNo.First(h => h.Id == "duel:79530:reaction");
        Assert.AreEqual(0, reactNo.Counters, "Meshachrer must not add a counter when Era.Get returns 0");
        Assert.AreEqual(0, reactNo.Frame, "Meshachrer no-gain frame must be 0");

        var (boardYes, hitsYes) = RunScenario(@"
Debug.AddCard(79530,0,0,LOCATION_SZONE,5,POS_FACEUP)
Debug.AddCard(32467459,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(95401059,1,1,LOCATION_DECK,0,POS_FACEDOWN)
", (p, step) => p.Kind == OcgPromptKind.IdleCommand ? p.EndPhase() : DefaultSelect(p),
            eraSource: (key, pl, code) => key == "pulsate_meshachrer_counter" ? 1 : 0);
        var reactYes = hitsYes.First(h => h.Id == "duel:79530:reaction");
        Assert.AreEqual(1, reactYes.Counters, "Meshachrer must add 1 counter when Era.Get returns 1");
        Assert.AreEqual(2, reactYes.Frame, "Meshachrer gain frame must set bit 1 (2)");

        // Activate 79530 ③ (5 counters -> remove 3, leaving 2 -> +600 ATK) to steal 14558127 from opp GY,
        // then attack directly so slave_torment fires with frame bit 0 (stolen attacker).
        bool activated = false;
        bool attacked = false;
        var (_, hitsStolen) = RunScenario(@"
Debug.AddCard(79530,0,0,LOCATION_SZONE,5,POS_FACEUP)
Debug.AddCard(14558127,1,1,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(95401059,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(95401059,1,1,LOCATION_DECK,0,POS_FACEDOWN)
", (p, step) =>
        {
            if (p.Player != 0) return null;
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!activated)
                {
                    int act = FindAct(p, 79530);
                    if (act >= 0) { activated = true; return p.Activate(act); }
                }
                if (!attacked && p.CanBattlePhase) return p.BattlePhase();
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (p.Attackers.Count > 0) { attacked = true; return p.Attack(0); }
                return p.Main2();
            }
            if (p.Kind == OcgPromptKind.YesNo) return p.Yes();
            return DefaultSelect(p);
        }, postReloadLua: "Duel.GetFieldCard(0,LOCATION_FZONE,0):AddCounter(COUNTER_MAGIC_STONE,5)");
        Assert.IsTrue(hitsStolen.Any(h => h.Id == "duel:79530:pulsate"), "79530 ③ should emit pulsate on stolen summon");
        var torment = hitsStolen.Single(h => h.Id == "duel:79530:slave_torment");
        Assert.AreEqual(1, torment.Frame, "Stolen attacker must set frame bit 0");
    }

    [Test]
    public static void PulsateMeshachrerProfileAndShadowTraitLossMatchApprovedRules()
    {
        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
        var applyTrait = typeof(EraDuelEvents).GetMethod("ApplyShadowTraitLoss", flags);
        Assert.IsNotNull(applyTrait);

        var target = UnityEngine.ScriptableObject.CreateInstance<Character_Trainable>();
        var owner = UnityEngine.ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            var instFlags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            typeof(Character_Trainable).GetField("_template", instFlags).SetValue(target, new CharaTrainableTemplate { Appearance = Humanoid_GenderAppearance.Female });
            target.Appearance = Humanoid_GenderAppearance.Female;
            target.Body = null;
            target.Relationships = new RelationshipManager();
            target.Relationships.CurrentPride = PrideLevel.High;
            _ = target.Stats;

            // Default (0 perms) -> obedience 0, closing "0", gain true
            EraDuelEvents.PulsateMeshachrerProfile(target, owner, out int ob0, out int str0, out string close0, out bool gain0);
            Assert.AreEqual(0, ob0);
            Assert.GreaterOrEqual(str0, 50);
            Assert.AreEqual("0", close0);
            Assert.IsTrue(gain0);

            // 59530: High pride drops to Medium; subsequent check returns false
            Assert.IsTrue((bool)applyTrait.Invoke(null, new object[] { 59530, target, true }));
            Assert.AreEqual(PrideLevel.Medium, target.Relationships.CurrentPride);
            Assert.IsFalse((bool)applyTrait.Invoke(null, new object[] { 59530, target, false }));

            // 59532: loses trait_PainSensitivity_insensitive
            target.Stats.AddTrait(Newtonsoft.Json.JsonConvert.DeserializeObject<Traits>("{\"trait_ID\":\"trait_PainSensitivity_insensitive\"}"));
            Assert.IsTrue(target.Stats.HasTrait("trait_PainSensitivity_insensitive"));
            Assert.IsTrue((bool)applyTrait.Invoke(null, new object[] { 59532, target, true }));
            Assert.IsFalse(target.Stats.HasTrait("trait_PainSensitivity_insensitive"));

            // 59535: loses trait_Chastity_caring
            target.Stats.AddTrait(Newtonsoft.Json.JsonConvert.DeserializeObject<Traits>("{\"trait_ID\":\"trait_Chastity_caring\"}"));
            Assert.IsTrue(target.Stats.HasTrait("trait_Chastity_caring"));
            Assert.IsTrue((bool)applyTrait.Invoke(null, new object[] { 59535, target, true }));
            Assert.IsFalse(target.Stats.HasTrait("trait_Chastity_caring"));

            // AddAbnormalExperience no-op stub exists and does not throw
            target.AddAbnormalExperience("shaddoll_pulsate_self_torment", "test");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(target);
            UnityEngine.Object.DestroyImmediate(owner);
        }
    }
}
