using System;
using System.Collections.Generic;
using System.IO;
using MistEra.Duels.Ocg;
using NUnit.Framework;

// Per-card automated tests for all 19 MadMachine (39901-39913, 79891-79894, 99665-99666),
// 2 tokens (139907, 139911), and 9 EraMindControl (79840-79848) Lua scripts.
// Verifies Master Rule mechanics, Arousal (発情) + narrated arousal_set/arousal_clear,
// Aphrodisiac Counters + narrated aphrodisiac_counter, stored character persistence,
// EraDuelistCode (39913), StageNotify AP polarity, and a full OcgDuelHost playout.
public static class OcgMadMachineChecks
{
    struct TriggerHit
    {
        public string Id;
        public int Seat;
        public int Doer;
        public int Counters;
        public int TargetCount;
        public int FirstOwner;
        public int FirstTarget;
    }

    static readonly List<string> scriptErrors = new List<string>();
    static int serial;

    static void Init()
    {
        string data = Path.Combine(Directory.GetParent(UnityEngine.Application.dataPath).FullName, "Data");
        OcgLibrary.InitializeDefault(data);
        string eraDir = Path.Combine(data, "Cards", "ERAOCG_nsfw");
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraDir, "EraMachines.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraDir, "EraIndecenturion.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraDir, "EraMindControl.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraDir, "EraSlaveTokens.json")));
        OcgLibrary.ScriptError -= OnScriptError;
        OcgLibrary.ScriptError += OnScriptError;
        scriptErrors.Clear();
    }

    static void OnScriptError(IntPtr duel, string text) { lock (scriptErrors) scriptErrors.Add(text); }

    static (OcgBoard board, List<TriggerHit> hits) RunScenario(string setupLua, Func<OcgPrompt, int, OcgReply?> decide, int maxSteps = 80)
    {
        Init();
        string name = "ocgmadmachinechecks_" + System.Threading.Interlocked.Increment(ref serial) + ".lua";
        OcgLibrary.SetVirtualScript(name, setupLua);
        var hits = new List<TriggerHit>();
        var board = new OcgBoard();
        using (var duel = OcgDuel.Create(5000 + (uint)serial))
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
                            FirstOwner = vals.Count > 3 ? vals[3] : -1,
                            FirstTarget = vals.Count > 4 ? vals[4] : 0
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
            EraEventChecks.AssertDuelNotifyMatchesComPolarity(h.Id, h.Doer, h.FirstTarget);
        return (board, hits);
    }

    static bool HasHit(List<TriggerHit> hits, string id, out TriggerHit found)
    {
        foreach (var h in hits) if (h.Id == id) { found = h; return true; }
        found = default;
        return false;
    }

    static void AssertActionBeforeArousalAndCounter(List<TriggerHit> hits, string action, int recipient)
    {
        var sequence = hits.FindAll(h => h.Id == action || h.Id == "duel:0:arousal_set" ||
            h.Id == "duel:0:aphrodisiac_counter");
        CollectionAssert.AreEqual(new[] { action, "duel:0:arousal_set", "duel:0:aphrodisiac_counter" },
            sequence.ConvertAll(h => h.Id));
        Assert.AreEqual(recipient, sequence[0].FirstTarget);
        Assert.AreEqual(recipient, sequence[1].FirstTarget);
        Assert.AreEqual(1, sequence[2].Counters);
    }

    static int FindAct(OcgPrompt p, uint code)
    {
        for (int i = 0; i < p.Activatable.Count; i++) if (p.Activatable[i].Card.Code == code) return i;
        return -1;
    }

    static int FindCard(OcgPrompt p, uint code)
    {
        for (int i = 0; i < p.Cards.Count; i++) if (p.Cards[i].Card.Code == code) return i;
        return -1;
    }

    static int CountMZone(OcgPlayerBoard pb, uint code)
    {
        int n = 0;
        foreach (var c in pb.MZone) if (c != null && c.Code == code) n++;
        return n;
    }

    static int CountSZone(OcgPlayerBoard pb, uint code)
    {
        int n = 0;
        foreach (var c in pb.SZone) if (c != null && c.Code == code) n++;
        return n;
    }

    static int CountList(List<OcgCardInfo> list, uint code)
    {
        int n = 0;
        foreach (var c in list) if (c != null && c.Code == code) n++;
        return n;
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

    // Standard female OCG monster: Dark Magician Girl (38033121)
    const uint DMG = 38033121;
    const string BaseHeader =
        "EraGenderTable={[38033121]=1,[39901]=1,[39902]=1,[39903]=1,[39904]=1,[39905]=1,[39906]=1,[39907]=1,[139907]=1,[39908]=1,[39909]=1,[39910]=1,[39911]=1,[139911]=1,[39912]=1,[39913]=1}\n" +
        "Era.InstallMaterialEvents()\n" +
        "Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)\n";

    [Test]
    public static void AllScriptsExistAndCatalogLoads()
    {
        Init();
        uint[] ids = {
            39901, 39902, 39903, 39904, 39905, 39906, 39907, 39908, 39909, 39910, 39911, 39912, 39913,
            79891, 79892, 79893, 79894, 99665, 99666,
            79840, 79841, 79842, 79843, 79844, 79845, 79846, 79847, 79848
        };
        foreach (uint id in ids)
        {
            Assert.IsTrue(OcgLibrary.TryGetCard(id, out _), $"Card {id} missing from OcgLibrary");
            Assert.IsTrue(OcgDuelHost.Supports(id), $"Script missing for card {id}");
        }
        Assert.IsTrue(OcgLibrary.TryGetCard(139907, out _), "Token 139907 missing");
        Assert.IsTrue(OcgLibrary.TryGetCard(139911, out _), "Token 139911 missing");
    }

    [Test]
    public static void DrillVibeGolem_39901_SummonStoreAndDischarge()
    {
        string lua = BaseHeader + @"
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39901,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(38033121,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()";
        bool activatedSp = false, activatedDis = false;
        var (board, hits) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!activatedSp)
                {
                    int idx = FindAct(p, 39901);
                    if (idx >= 0) { activatedSp = true; return p.Activate(idx); }
                }
                if (!activatedDis)
                {
                    // After storing DMG's code, check either DMG or 39901 in Activatable
                    int idx = FindAct(p, DMG);
                    if (idx < 0) idx = FindAct(p, 39901);
                    if (idx >= 0) { activatedDis = true; return p.Activate(idx); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return DefaultSelect(p);
        });
        Assert.IsTrue(activatedSp, "39901 ① should activate");
        Assert.IsTrue(activatedDis, "39901 ④ should activate");
        var golem = FindMZone(board.Players[0], 39901);
        Assert.IsNotNull(golem, "39901 should be on field");
        Assert.AreEqual(DMG, golem.CurrentCode, "39901 should store DMG's code");
        Assert.IsTrue(HasHit(hits, "duel:39901:call", out _), "39901 call trigger");
        Assert.IsTrue(HasHit(hits, "duel:0:aphrodisiac_counter", out _), "aphrodisiac_counter narrated trigger");
    }

    [Test]
    public static void SiliconeChainsawGolem_39902_CounterAtkBoost()
    {
        string lua = BaseHeader + @"
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39902,0,0,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
Debug.AddCard(38033121,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.ReloadFieldEnd()";
        bool used = false;
        var (board, hits) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!used)
                {
                    int idx = FindAct(p, 39902);
                    if (idx >= 0) { used = true; return p.Activate(idx); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return DefaultSelect(p);
        });
        var c = FindMZone(board.Players[0], 39902);
        Assert.IsNotNull(c);
        Assert.AreEqual(3500, c.Attack, "39902 should gain +500 ATK from 1 Aphrodisiac Counter");
        Assert.IsTrue(HasHit(hits, "duel:0:aphrodisiac_counter", out _));
    }

    [Test]
    public static void FakePenisPawn_39903_SearchAndLaser_39904_Arousal()
    {
        string lua = BaseHeader + @"
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39903,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(39904,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(79891,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(38033121,1,1,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()";
        bool summoned39903 = false, sp39904 = false, searched39904 = false, usedLaser = false;
        var (board, hits) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!summoned39903)
                {
                    summoned39903 = true;
                    return p.Summon(0);
                }
                if (!sp39904)
                {
                    int idx = FindAct(p, 39904);
                    if (idx >= 0) { sp39904 = true; return p.Activate(idx); }
                }
                if (!usedLaser)
                {
                    int idx = FindAct(p, 39904);
                    if (idx >= 0) { usedLaser = true; return p.Activate(idx); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int idx = FindAct(p, 39903);
                if (idx >= 0) return p.Chain(idx);
                idx = FindAct(p, 39904);
                if (idx >= 0 && !searched39904) { searched39904 = true; return p.Chain(idx); }
                return p.Pass();
            }
            return DefaultSelect(p);
        });
        Assert.IsTrue(sp39904, "39904 should SS itself from hand");
        Assert.AreEqual(1, CountList(board.Players[0].Hand, 79891), "39904 ② should search 79891");
        var oppDmg = FindMZone(board.Players[1], DMG);
        Assert.AreEqual(400, oppDmg.Attack, "DMG 2000 - 1600 = 400 ATK");
        Assert.IsTrue(HasHit(hits, "duel:0:arousal_set", out _), "39904 laser should emit arousal_set");
        Assert.IsTrue(HasHit(hits, "duel:39904:laser", out _));
        Assert.IsTrue(HasHit(hits, "duel:0:aphrodisiac_counter", out _));
        AssertActionBeforeArousalAndCounter(hits, "duel:39904:laser", 38033121);
    }

    [Test]
    public static void PawnAttackResolvesCombatantBeforeCounterSelection()
        => CheckPawnAttack(38033121, "counter_weak");

    [TestCase(1799, "counter")]
    [TestCase(1800, "counter")]
    [TestCase(1801, "counter_weak")]
    public static void PawnAttackChecksCounterThresholdBeforeArousal(int attack, string trigger)
        => CheckPawnAttack((int)DMG, trigger, attack);

    [TestCase(0, "pulse")]
    [TestCase(1800, "pulse")]
    [TestCase(1801, "counter_weak")]
    public static void PawnAttackChecksTrudeaThresholdBeforeArousal(int attack, string trigger)
        => CheckPawnAttack(59792, trigger, attack);

    [TestCase(0, "pulse_v")]
    [TestCase(1800, "pulse_v")]
    [TestCase(1801, "counter_weak")]
    public static void PawnAttackChecksPrimeraThresholdBeforeArousal(int attack, string trigger)
        => CheckPawnAttack(59791, trigger, attack);

    [TestCase(1799, "legatia")]
    [TestCase(1800, "legatia")]
    [TestCase(1801, null)]
    [TestCase(0, null)] // Legatia's printed 3500 ATK
    public static void PawnAttackLegatiaUsesBothPilotsOnlyAtOrAboveThreshold(int attack, string trigger)
        => CheckPawnAttack(15982593, trigger, attack);

    [Test]
    public static void PawnAttackRecognizesLegatiaEraOrigin()
        => CheckPawnAttack(15982593, "legatia", 1800, 52320);

    static void CheckPawnAttack(int target, string trigger, int attack = 0, int origin = 0)
    {
        int recipient = origin == 0 ? target : origin;
        string lua = BaseHeader + $@"
EraGenderTable[{recipient}]=1
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39903,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
local tc=Debug.AddCard({target},1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
if {origin}~=0 then Era.SetOrigin(tc,{origin},1) end
if {attack}>0 then
    local e=Effect.CreateEffect(tc)
    e:SetType(EFFECT_TYPE_SINGLE)
    e:SetCode(EFFECT_SET_BASE_ATTACK)
    e:SetValue({attack})
    tc:RegisterEffect(e)
end";
        bool battle = false, attacked = false;
        var (_, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (battle) return null;
                battle = true;
                return p.BattlePhase();
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (attacked || p.Attackers.Count == 0) return null;
                attacked = true;
                return p.Attack(0);
            }
            return DefaultSelect(p);
        });
        var scenes = hits.FindAll(h => h.Id.StartsWith("duel:39903:", StringComparison.Ordinal));
        if (trigger == null)
        {
            Assert.IsEmpty(scenes);
            var effects = hits.FindAll(h => h.Id == "duel:0:arousal_set" || h.Id == "duel:0:aphrodisiac_counter");
            CollectionAssert.AreEqual(new[] { "duel:0:arousal_set", "duel:0:aphrodisiac_counter" }, effects.ConvertAll(h => h.Id));
            Assert.AreEqual(recipient, effects[0].FirstTarget);
            Assert.AreEqual(1, effects[1].Counters);
        }
        else
        {
            Assert.AreEqual(1, scenes.Count);
            Assert.AreEqual(1, scenes[0].FirstOwner);
            Assert.AreEqual(1, scenes[0].TargetCount);
            AssertActionBeforeArousalAndCounter(hits, "duel:39903:" + trigger, recipient);
        }
        Assert.AreEqual(39903, hits.Find(h => h.Id == "duel:0:aphrodisiac_counter").FirstTarget);
    }

    [Test]
    public static void PlantBoxSpreadResolvesBeforeStatusAndCounter()
    {
        // Control both seats so the opposing AI cannot activate cycle.
        string lua = BaseHeader.Replace("+DUEL_SIMPLE_AI", "") + @"
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39903,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(39912,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()";
        bool summoned = false;
        var (_, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (summoned) return null;
                summoned = true;
                return p.Summon(0);
            }
            // Isolate the mandatory spread. The optional Quick Effect puts
            // another counter on the Plant Box itself in the next chain.
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int mandatory = p.Activatable.FindIndex(a => a.Forced);
                return mandatory >= 0 ? p.Chain(mandatory) : p.Pass();
            }
            return DefaultSelect(p);
        });
        AssertActionBeforeArousalAndCounter(hits, "duel:39912:spread", 39903);
        Assert.AreEqual(39903, hits.Find(h => h.Id == "duel:0:aphrodisiac_counter").FirstTarget);
    }

    [Test]
    public static void SandbagProvokeAppliesArousalFirstForEachRecipient()
    {
        string lua = BaseHeader + @"
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(38033121,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39903,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(39905,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()";
        bool battle = false;
        var (_, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (battle) return null;
                battle = true;
                return p.BattlePhase();
            }
            if (p.Kind == OcgPromptKind.BattleCommand) return null;
            return DefaultSelect(p);
        });
        var sequence = hits.FindAll(h => h.Id == "duel:0:arousal_set" || h.Id == "duel:39905:provoke");
        CollectionAssert.AreEqual(new[] { "duel:0:arousal_set", "duel:39905:provoke",
            "duel:0:arousal_set", "duel:39905:provoke" }, sequence.ConvertAll(h => h.Id));
        Assert.AreEqual(sequence[0].FirstTarget, sequence[1].FirstTarget);
        Assert.AreEqual(sequence[2].FirstTarget, sequence[3].FirstTarget);
        Assert.AreNotEqual(sequence[0].FirstTarget, sequence[2].FirstTarget);
    }

    [Test]
    public static void SandbagDefeatAffectsSurvivingOpponent()
    {
        string lua = BaseHeader + @"
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(38033121,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39905,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()";
        bool battle = false, attacked = false;
        var (_, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (battle) return null;
                battle = true;
                return p.BattlePhase();
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (attacked || p.Attackers.Count == 0) return null;
                attacked = true;
                return p.Attack(0);
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return DefaultSelect(p);
        });
        Assert.IsTrue(attacked);
        var defeat = hits.FindAll(hit => hit.Id == "duel:39905:defeated");
        Assert.AreEqual(1, defeat.Count);
        Assert.AreEqual(38033121, defeat[0].FirstTarget);
    }

    [Test]
    public static void WeredogGolem_39906_ReplaceAndDrugPlantBox_39912()
    {
        string lua = BaseHeader + @"
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39906,0,0,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
Debug.AddCard(39912,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(39903,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(38033121,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool used39912 = false, used39906 = false;
        var (board, hits) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!used39912)
                {
                    int idx = FindAct(p, 39912);
                    if (idx >= 0) { used39912 = true; return p.Activate(idx); }
                }
                if (!used39906)
                {
                    int idx = FindAct(p, 39906);
                    if (idx >= 0) { used39906 = true; return p.Activate(idx); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return DefaultSelect(p);
        });
        Assert.IsTrue(used39912 && used39906);
        Assert.AreEqual(1, CountMZone(board.Players[0], 39912));
        Assert.AreEqual(1, CountMZone(board.Players[0], 39903));
        Assert.IsTrue(HasHit(hits, "duel:39912:infect", out _));
        Assert.IsTrue(HasHit(hits, "duel:39906:awaken", out _));
        Assert.IsTrue(HasHit(hits, "duel:0:arousal_set", out _));
        Assert.IsTrue(HasHit(hits, "duel:0:aphrodisiac_counter", out _));
        var intake = hits.FindAll(h => h.Doer == 39912 && h.Id.StartsWith("duel:", StringComparison.Ordinal));
        CollectionAssert.AreEqual(new[] { "duel:39912:infect", "duel:0:aphrodisiac_counter",
            "duel:0:aphrodisiac_counter", "duel:0:arousal_set", "duel:0:arousal_set" },
            intake.ConvertAll(h => h.Id));
    }

    [Test]
    public static void LuxuryMaidnoid_39907_ContactSummonAndBuff()
    {
        string lua = BaseHeader + @"
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39907,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(39901,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39903,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(39904,0,0,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
Debug.AddCard(39905,0,0,LOCATION_MZONE,3,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()";
        bool summoned = false;
        var (board, _) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!summoned)
                {
                    int idx = FindAct(p, 39907);
                    if (idx >= 0) { summoned = true; return p.Activate(idx); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return DefaultSelect(p);
        });
        Assert.IsTrue(summoned);
        Assert.AreEqual(1, CountMZone(board.Players[0], 39907));
        // 3 Females in GY (39901, 39903, 39904) -> 39905 gains 900 ATK (500 -> 1400)
        var sandbag = FindMZone(board.Players[0], 39905);
        Assert.IsNotNull(sandbag);
        Assert.AreEqual(1400, sandbag.Attack, "39907 ① should buff non-Fusion MadMachine by 300 x 3 = 900");
    }

    [Test]
    public static void SplendButlernoid_39911_PunishmentCrossAndRelease()
    {
        string lua = BaseHeader + @"
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39911,0,0,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
Debug.AddCard(39903,0,0,LOCATION_DECK,0,POS_FACEDOWN)
local dmg=Debug.AddCard(38033121,1,1,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
dmg:EnableCounterPermit(COUNTER_APHRODISIAC,LOCATION_ONFIELD)
dmg:AddCounter(COUNTER_APHRODISIAC,2)";
        bool usedCross = false, wentEnd = false, usedRelease = false;
        var (board, hits) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!usedCross)
                {
                    int idx = FindAct(p, 39911);
                    if (idx >= 0) { usedCross = true; return p.Activate(idx); }
                }
                if (!wentEnd) { wentEnd = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int idx = FindAct(p, 39911);
                if (idx >= 0 && !usedRelease) { usedRelease = true; return p.Chain(idx); }
                return p.Pass();
            }
            if (p.Kind == OcgPromptKind.SelectCard)
            {
                int idx = FindCard(p, DMG);
                return p.Select(new[] { idx >= 0 ? idx : 0 });
            }
            return DefaultSelect(p);
        });
        Assert.IsTrue(usedCross, "39911 ① should place 3rd counter & move DMG to S/T as 139911");
        var revived = FindMZone(board.Players[0], 39903);
        Assert.IsNotNull(revived, "39911 ③ should send 139911 at End Phase & SS 39903");
        Assert.AreEqual(DMG, revived.CurrentCode, "Summoned 39903 should inherit DMG's stored character code");
        Assert.IsTrue(HasHit(hits, "duel:39911:cross", out _));
        Assert.IsTrue(HasHit(hits, "duel:39911:release", out _));
    }

    [Test]
    public static void SlavePlayhouseField_39913_DuelistSummonAndDummyGate()
    {
        // With EraDuelistCode[1] = 38033121 and LP <= 1000 -> activates and summons 0/0 aroused DMG
        string luaValid = BaseHeader + @"
EraDuelistCode={[0]=0,[1]=38033121}
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,1000,0,0)
Debug.AddCard(39913,0,0,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()";
        bool usedValid = false;
        var (boardValid, hitsValid) = RunScenario(luaValid, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!usedValid)
                {
                    int idx = FindAct(p, 39913);
                    if (idx >= 0) { usedValid = true; return p.Activate(idx); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return DefaultSelect(p);
        });
        Assert.IsTrue(usedValid, "39913 ② should activate when EraDuelistCode[1] > 0 and LP <= 1000");
        var av = FindMZone(boardValid.Players[1], DMG);
        Assert.IsNotNull(av, "Opponent duelist should be summoned to opponent's MZONE");
        Assert.AreEqual(0, av.Attack);
        Assert.AreEqual(0, av.Defense);
        Assert.IsTrue(HasHit(hitsValid, "duel:39913:avatar", out _));
        Assert.IsTrue(HasHit(hitsValid, "duel:0:arousal_set", out _));

        // With EraDuelistCode[1] = DuelistAvatarSeat1 (100069, real NPC duelist without a bound deck card) -> activates & summons 100069
        string luaAvatar = BaseHeader + @"
EraDuelistCode={[0]=100068,[1]=100069}
EraGenderTable[100069]=1
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,1000,0,0)
Debug.AddCard(39913,0,0,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()";
        bool usedAvatar = false;
        var (boardAvatar, hitsAvatar) = RunScenario(luaAvatar, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!usedAvatar)
                {
                    int idx = FindAct(p, 39913);
                    if (idx >= 0) { usedAvatar = true; return p.Activate(idx); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return DefaultSelect(p);
        });
        Assert.IsTrue(usedAvatar, "39913 ② should activate for real NPC duelist using DuelistAvatarSeat1 (100069)");
        Assert.IsNotNull(FindMZone(boardAvatar.Players[1], (uint)OcgDuelHost.DuelistAvatarSeat1), "100069 avatar token should be on opponent's MZONE");
        Assert.IsTrue(HasHit(hitsAvatar, "duel:39913:avatar", out _));

        // With EraDuelistCode[1] = 0 (dummy) -> cannot activate
        string luaDummy = BaseHeader + @"
EraDuelistCode={[0]=0,[1]=0}
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,1000,0,0)
Debug.AddCard(39913,0,0,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()";
        bool canActivateDummy = false;
        RunScenario(luaDummy, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                canActivateDummy = FindAct(p, 39913) >= 0;
                return null;
            }
            return p.Pass();
        });
        Assert.IsFalse(canActivateDummy, "39913 ② must not activate against a dummy (EraDuelistCode == 0)");
    }

    [Test]
    public static void SpellsTraps_And_EraMindControl_79840_EndPhaseBurn()
    {
        string lua = BaseHeader + @"
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(79891,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(79892,0,0,LOCATION_HAND,1,POS_FACEDOWN)
Debug.AddCard(79893,0,0,LOCATION_HAND,2,POS_FACEDOWN)
Debug.AddCard(39903,0,0,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
Debug.AddCard(39904,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39905,0,0,LOCATION_DECK,1,POS_FACEDOWN)
Debug.AddCard(38033121,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(79840,0,0,LOCATION_HAND,3,POS_FACEDOWN)
Debug.AddCard(79841,0,0,LOCATION_HAND,4,POS_FACEDOWN)
Debug.AddCard(39901,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool act79840 = false, act79893 = false, wentEnd = false;
        var (board, hits) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!act79840)
                {
                    int idx = FindAct(p, 79840);
                    if (idx >= 0) { act79840 = true; return p.Activate(idx); }
                }
                if (!act79893)
                {
                    int idx = FindAct(p, 79893);
                    if (idx >= 0) { act79893 = true; return p.Activate(idx); }
                }
                if (!wentEnd) { wentEnd = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return DefaultSelect(p);
        });
        Assert.IsTrue(act79840 && act79893);
        Assert.AreEqual(7900, board.Players[0].LP, "Only the held 79841 deals 100 at End Phase.");
        Assert.IsEmpty(board.Players[1].Hand, "A command must not grant a replacement draw.");
        Assert.AreEqual(1, CountSZone(board.Players[0], 79893));
        Assert.IsTrue(HasHit(hits, "duel:79893:castle", out _));
        Assert.IsTrue(HasHit(hits, "duel:79840:control", out var command));
        Assert.AreEqual(0, command.Seat);
    }

    [Test]
    public static void PrisonerContainerUsesBanishedCostBeforeProtectingAnotherCard()
    {
        string lua = BaseHeader + @"
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(99665,0,0,LOCATION_SZONE,0,POS_FACEUP)
Debug.AddCard(39904,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(38033121,1,1,LOCATION_GRAVE,0,POS_FACEUP)
Debug.ReloadFieldEnd()";
        bool used = false;
        var (board, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (used) return null;
                used = true;
                int i = FindAct(p, 99665);
                Assert.GreaterOrEqual(i, 0);
                return p.Activate(i);
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return DefaultSelect(p);
        });
        Assert.AreEqual(1, CountList(board.Players[1].Removed, DMG));
        Assert.IsFalse(HasHit(hits, "duel:99665:shield", out _));
        var sequence = hits.FindAll(h => h.Id == "duel:99665:box" || h.Id == "duel:0:aphrodisiac_counter");
        CollectionAssert.AreEqual(new[] { "duel:99665:box", "duel:0:aphrodisiac_counter" }, sequence.ConvertAll(h => h.Id));
        Assert.AreEqual(0, sequence[0].Seat);
        Assert.AreEqual(1, sequence[0].FirstOwner);
        Assert.AreEqual(DMG, sequence[0].FirstTarget);
        Assert.AreEqual(39904, sequence[1].FirstTarget);
        Assert.AreEqual(2, sequence[1].Counters);
    }

    [Test]
    public static void PrisonerContainerShieldsDefendingMachineBeforeBattleCounter()
    {
        string lua = BaseHeader.Replace("+DUEL_SIMPLE_AI", "") + @"
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(38033121,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(99665,1,1,LOCATION_SZONE,0,POS_FACEUP)
Debug.AddCard(39904,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()";
        bool attacked = false;
        var (board, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand) return p.BattlePhase();
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (attacked || p.Attackers.Count == 0) return null;
                attacked = true;
                return p.Attack(0);
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int shield = FindAct(p, 99665);
                return attacked && shield >= 0 ? p.Chain(shield) : p.Pass();
            }
            return DefaultSelect(p);
        });
        Assert.IsTrue(attacked);
        Assert.IsFalse(HasHit(hits, "duel:99665:box", out _));
        var sequence = hits.FindAll(h => h.Id == "duel:99665:shield" || h.Id == "duel:0:aphrodisiac_counter");
        CollectionAssert.AreEqual(new[] { "duel:99665:shield", "duel:0:aphrodisiac_counter" }, sequence.ConvertAll(h => h.Id));
        Assert.AreEqual(1, sequence[0].Seat);
        Assert.AreEqual(39904, sequence[0].FirstTarget);
        Assert.AreEqual(39904, sequence[1].FirstTarget);
        Assert.AreEqual(1, sequence[1].Counters);
        Assert.IsNotNull(FindMZone(board.Players[1], 39904), "1600 ATK defender survives 2000 ATK");
    }

    // One represented female in the opponent deck and one unbound female. Production
    // must neither move the chosen copy nor substitute an unbound body when it is absent.
    static string ProductionHeader(bool represented) =>
        BaseHeader.Replace("+DUEL_SIMPLE_AI", "") + (represented ? "EraCharacterTable={[38033121]=true}\n" : "EraCharacterTable={}\n") + @"
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39905,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(38033121,1,1,LOCATION_DECK,1,POS_FACEDOWN)
";

    static void CheckProduction(OcgBoard board, List<TriggerHit> hits, string id, bool expected)
    {
        var production = hits.FindAll(h => h.Id == id);
        Assert.AreEqual(expected ? 1 : 0, production.Count, id);
        Assert.AreEqual(2, board.Players[1].DeckCount);
        Assert.AreEqual(1, CountList(board.Players[1].Deck, DMG));
        if (!expected) return;
        Assert.AreEqual(0, production[0].Seat);
        Assert.AreEqual(1, production[0].TargetCount);
        Assert.AreEqual(1, production[0].FirstOwner);
        Assert.AreEqual(DMG, production[0].FirstTarget);
    }

    [TestCase(2, true, true)]
    [TestCase(1, true, true)]
    [TestCase(2, true, false)]
    [TestCase(2, false, true)]
    public static void PlantBoxRefineNeedsThresholdHostAndExternalCaptive(int prior, bool host, bool captive)
    {
        string lua = ProductionHeader(captive) + @"
local box=Debug.AddCard(39912,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
local held=Debug.AddCard(39903,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(39904,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
box:AddCounter(COUNTER_APHRODISIAC," + prior + ")" + (host ? "\nEra.MachineIntake(box,held)" : "");
        bool used = false;
        var (board, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (used) return null;
                used = true;
                int i = FindAct(p, 39912);
                Assert.GreaterOrEqual(i, 0);
                return p.Activate(i);
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return DefaultSelect(p);
        });
        Assert.AreEqual(prior == 2 ? 1 : 0, CountList(board.Players[0].Hand, 39904));
        Assert.AreEqual(host, HasHit(hits, "duel:39912:cycle", out var cycle));
        if (host)
        {
            Assert.AreEqual(39903, cycle.FirstTarget);
            Assert.AreEqual(prior + 1, cycle.Counters);
        }
        CheckProduction(board, hits, "duel:39912:refine", prior == 2 && host && captive);
        if (prior == 2 && host && captive)
            Assert.Less(hits.FindIndex(h => h.Id == "duel:39912:cycle"), hits.FindIndex(h => h.Id == "duel:39912:refine"));
    }

    [TestCase(79892, true)]
    [TestCase(79892, false)]
    [TestCase(39913, true)]
    [TestCase(39913, false)]
    public static void ProductionFollowsSuccessfulSummonOrPlacement(int card, bool captive)
    {
        string lua = ProductionHeader(captive) + (card == 79892
            ? "Debug.AddCard(79892,0,0,LOCATION_SZONE,0,POS_FACEUP)"
            : @"Debug.AddCard(39913,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(79892,0,0,LOCATION_DECK,0,POS_FACEDOWN)") + @"
Debug.AddCard(39901,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(39903,0,0,LOCATION_GRAVE,1,POS_FACEUP)
Debug.AddCard(39904,0,0,LOCATION_GRAVE,2,POS_FACEUP)
Debug.ReloadFieldEnd()";
        bool used = false;
        var (board, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (used) return null;
                used = true;
                int i = FindAct(p, (uint)card);
                Assert.GreaterOrEqual(i, 0);
                return p.Activate(i);
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int i = FindAct(p, 39913);
                return i >= 0 ? p.Chain(i) : p.Pass();
            }
            return DefaultSelect(p);
        });
        Assert.AreEqual(1, CountMZone(board.Players[0], card == 79892 ? 39901u : 39913u));
        Assert.AreEqual(1, CountSZone(board.Players[0], 79892));
        Assert.IsFalse(HasHit(hits, "duel:39913:avatar", out _));
        Assert.IsFalse(HasHit(hits, "duel:79892:customize", out _));
        CheckProduction(board, hits, $"duel:{card}:produce", captive);
    }

    [TestCase(true)]
    [TestCase(false)]
    public static void ChainHoleProductionFollowsFieldGroup(bool captive)
    {
        string lua = ProductionHeader(captive) + @"
Debug.AddCard(99666,0,0,LOCATION_SZONE,0,POS_FACEUP)
Debug.AddCard(39903,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()";
        bool battle = false;
        var (board, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (battle) return null;
                battle = true;
                return p.BattlePhase();
            }
            if (p.Kind == OcgPromptKind.BattleCommand) return null;
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int i = FindAct(p, 99666);
                return battle && i >= 0 ? p.Chain(i) : p.Pass();
            }
            return DefaultSelect(p);
        });
        Assert.IsTrue(HasHit(hits, "duel:99666:spread", out var field));
        Assert.AreEqual(39903, field.FirstTarget);
        CheckProduction(board, hits, "duel:99666:produce", captive);
        if (captive)
            Assert.Less(hits.FindIndex(h => h.Id == "duel:99666:spread"), hits.FindIndex(h => h.Id == "duel:99666:produce"));
    }

    [Test]
    public static void Customize_HornetDronesKagari_RetainsRayeAndActivatingSeat()
    {
        Init();
        string path = Path.Combine(UnityEngine.Application.dataPath, "..", "Mods", "OcgScripts", "Cards", "OCG", "SkyStriker.json");
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(path));
        var characters = new Dictionary<int, string>();
        foreach (var card in Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(path))["Cards"]["modules"]["SkyStriker"]["data"])
            characters[(int)card["id"]] = (string)card["eraCharacter"];

        // Seat 0 goes second, so the notification's core player must be remapped from 1.
        uint[] draws = { 52340444, 79892, DMG };
        uint[] main = { 52340444, 79892, 39904, DMG };
        uint[] extra = { 63288573 };
        const uint roze = 37351133;
        var genders = OcgDuelHost.GenderTable(new uint[] { 52340445, 63288573, 39904, roze }, null);
        using var host = new OcgDuelHost(79892, new[] { main, new[] { DMG, DMG, roze } },
            new[] { extra, Array.Empty<uint>() }, 1, false, false, startHand: 2, genders: genders,
            topCards: new[] { draws, new[] { DMG, DMG } });
        var snapshot = typeof(OcgDuelHost).GetMethod("CopyEventCards",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        Assert.IsNotNull(snapshot);
        int count = 0, seat = -1, action = 0;
        int originalAttack = -1;
        int[] payload = null, records = null, aroused = null;
        host.StageNotified += (id, owner, values) =>
        {
            if (id == "duel:0:arousal_set" && values[4] == 63288573 && count == 0)
                aroused = (int[])snapshot.Invoke(host, null);
            if (id != "duel:79892:customize") return;
            count++;
            seat = owner;
            payload = values;
            records = (int[])snapshot.Invoke(host, null);
        };
        host.Step();
        int core = host.SeatToCore(0);
        for (int step = 0; step < 60 && host.AwaitingHuman; step++)
        {
            var p = host.Prompt;
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (host.PromptSeat == 1) { host.Reply(p.EndPhase()); continue; }
                if (action == 4) break;
                if (action == 3) originalAttack = FindMZone(host.Board.Players[core], 63288573).Attack;
                if (action == 1)
                {
                    Assert.IsNotNull(FindMZone(host.Board.Players[core], 52340445));
                    int link = p.SpSummonable.FindIndex(c => c.Code == 63288573);
                    Assert.GreaterOrEqual(link, 0);
                    host.Reply(p.SpSummon(link));
                }
                else
                {
                    int index = FindAct(p, action == 0 ? 52340444u : 79892u);
                    Assert.GreaterOrEqual(index, 0, "activation at step " + action);
                    host.Reply(p.Activate(index));
                }
                action++;
            }
            else if (p.Kind == OcgPromptKind.SelectUnselect) host.Reply(p.Finishable ? p.Finish() : p.Pick(0));
            else if (p.Kind == OcgPromptKind.SelectChain) host.Reply(p.Pass());
            else if (p.Kind == OcgPromptKind.EffectYesNo) host.Reply(p.No());
            else host.Reply(DefaultSelect(p));
        }
        Assert.IsEmpty(scriptErrors, string.Join("\n", scriptErrors));
        Assert.IsTrue(string.IsNullOrEmpty(host.Error), host.Error);
        Assert.AreEqual(4, action);
        Assert.AreEqual(1, CountList(host.Board.Players[core].Grave, 39904));
        Assert.IsNotNull(FindMZone(host.Board.Players[core], 63288573));
        Assert.AreEqual(1, count);
        Assert.AreEqual(0, seat);
        // JP 79892 L195–268. The target is the opponent's deck captive, not the buffed ally.
        CollectionAssert.AreEqual(new[] { 39904, 0, 1, 1 - core, (int)roze }, payload);
        Assert.AreEqual(1, host.Board.Players[1 - core].DeckCount);
        Assert.GreaterOrEqual(records.Length, 15);
        Assert.AreEqual(0, records[0]);
        Assert.AreEqual(39904, records[1]);
        Assert.AreEqual(1, records[5]);
        Assert.AreEqual(payload[4], records[6]);
        Assert.AreEqual("era_duel_2001", characters[records[6]]);
        Assert.Greater(records[7], 0);
        Assert.AreNotEqual(records[2], records[7]);
        Assert.AreEqual(OcgEraCards.GenderFemale, records[8] & 255);
        Assert.AreEqual(0, (records[8] >> 8) & 16, "The deck captive has no field arousal");
        Assert.AreEqual(roze, records[9]);
        Assert.IsNotNull(aroused, "Arousal precedes customize");
        Assert.AreEqual(63288573, aroused[6]);
        Assert.AreEqual(-1 - core, records[10]);
        Assert.AreEqual(63288573, records[11]);
        Assert.AreEqual("era_duel_2000", characters[26077387]);
        Assert.AreEqual(characters[26077387], characters[records[11]], "Kagari uses Raye's catalog identity");
        Assert.AreEqual(aroused[7], records[12], "Arousal and field snapshot identify one physical Kagari");
        Assert.Greater(records[12], 0);
        Assert.AreNotEqual(records[2], records[12]);
        Assert.AreNotEqual(records[7], records[12]);
        Assert.AreEqual(OcgEraCards.GenderFemale, records[13] & 255);
        Assert.AreNotEqual(0, (records[13] >> 8) & 16);
        Assert.AreEqual(63288573, records[14]);

        var kagari = FindMZone(host.Board.Players[core], 63288573);
        Assert.Greater(originalAttack, 0);
        Assert.AreEqual(originalAttack + 1000, kagari.Attack);
        var effects = new List<OcgEffectInfo>();
        Assert.IsTrue(OcgInspection.Card(host, 0, kagari.Location, kagari.Sequence, effects, 0));
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
        var panel = typeof(scr_Menu_DuelCanvas);
        var archetype = panel.GetMethod("AddedArchetype", flags);
        var inactive = panel.GetMethod("InactiveArousalLimit", flags);
        bool Hidden(OcgEffectInfo effect) => (bool)inactive.Invoke(null, new object[] { effect, effects });
        Assert.IsTrue(effects.Exists(e => e.Aroused));
        Assert.IsTrue(effects.Exists(e => e.Source == 79892 &&
            (string)archetype.Invoke(null, new object[] { e }) == "MadMachine"));
        var members = new List<string> { "Striker", "Ace" };
        var seen = new HashSet<string>(members);
        var addMembers = panel.GetMethod("AddLiveMembers", flags);
        var added = (HashSet<string>)addMembers.Invoke(null, new object[] { effects, seen, members });
        CollectionAssert.AreEquivalent(new[] { "MadMachine" }, added, "Only the newly granted keyword gets the ATK boost color");
        Assert.IsNull(addMembers.Invoke(null, new object[] { effects, seen, members }),
            "An already present keyword gets no additional highlight");
        CollectionAssert.AreEqual(new[] { "Striker", "Ace", "MadMachine" }, members);
        Assert.IsNull(archetype.Invoke(null, new object[] { new OcgEffectInfo { Code = 334, Value = 0xe10 } }),
            "Printed membership is not a granted effect");
        var limit = effects.Find(e => e.Code == 85);
        Assert.AreEqual(85, limit.Code);
        Assert.IsTrue(Hidden(limit), "The arousal attack restriction is inactive");
        Assert.IsFalse(Hidden(new OcgEffectInfo { Code = 85, Type = 1 }), "Other restrictions still apply");
        effects.RemoveAll(e => e.Code == 0x2000e0e6);
        Assert.IsFalse(Hidden(limit), "Ordinary arousal still restricts attacks");

        host.Reply(host.Prompt.BattlePhase());
        for (int i = 0; i < 10 && host.Prompt.Kind == OcgPromptKind.SelectChain; i++)
            host.Reply(host.Prompt.Pass());
        Assert.AreEqual(OcgPromptKind.BattleCommand, host.Prompt.Kind);
        Assert.IsTrue(host.Prompt.Attackers.Exists(a => a.Card.Code == 63288573));
    }

    [TestCase(1000, true)]
    [TestCase(1000, false)]
    [TestCase(8000, true)]
    public static void BattleResolvesBeforeDarkVictory(int life, bool defender)
    {
        Init();
        uint[] first = { DMG, DMG, DMG };
        uint[] second = { 39901, 39901, 39901 };
        using var host = new OcgDuelHost(39901, new[] { first, second },
            new[] { Array.Empty<uint>(), Array.Empty<uint>() }, 0, false, false,
            lp: life, startHand: 1, dark: true, genders: new Dictionary<int, int> { [(int)DMG] = 1 });
        int revivals = 0;
        host.StageNotified += (id, seat, values) =>
        {
            if (id == "duel:39901:revive") revivals++;
        };
        host.Advance();
        if (defender)
            Assert.IsTrue(host.DebugMoveCard(0, OcgLocation.Hand, 0, 0, OcgLocation.MZone, 0, OcgPosition.FaceUpAttack));
        host.Reply(host.Prompt.EndPhase());
        Assert.AreEqual(1, host.PromptSeat);
        Assert.IsTrue(host.DebugMoveCard(1, OcgLocation.Hand, 0, 1, OcgLocation.MZone, 0, OcgPosition.FaceUpAttack));
        host.Reply(host.Prompt.BattlePhase());
        Assert.AreEqual(OcgPromptKind.BattleCommand, host.Prompt.Kind);
        host.Reply(host.Prompt.Attack(0));
        bool checkedTrigger = false;
        for (int i = 0; i < 30 && host.AwaitingHuman && host.Prompt.Kind != OcgPromptKind.BattleCommand; i++)
        {
            if (!checkedTrigger && defender && host.FirstWinner >= 0)
            {
                var save = host.CreateSave();
                Assert.IsTrue(save.victoryPending);
                using var restored = OcgDuelHost.Restore(save);
                Assert.IsFalse(restored.RestoreFailed, restored.Error);
                Assert.IsTrue(restored.AwaitingHuman);
                ResolveBattlePrompts(restored);
                Assert.IsTrue(restored.VictoryPending);
                save.victoryPending = false; // Already continued in an older version.
                using var continued = OcgDuelHost.Restore(save);
                Assert.IsFalse(continued.RestoreFailed, continued.Error);
                ResolveBattlePrompts(continued);
                Assert.IsFalse(continued.VictoryPending);
                Assert.IsTrue(continued.AwaitingHuman);
                checkedTrigger = true;
            }
            host.Reply(DefaultSelect(host.Prompt));
        }
        Assert.AreEqual(defender && life == 1000, checkedTrigger);
        int end = host.Log.FindIndex(e => e.Kind == OcgMsg.DamageStepEnd);
        Assert.GreaterOrEqual(end, 0, host.Error);
        Assert.AreEqual(defender ? 1 : 0, revivals);
        Assert.AreEqual(life == 1000, host.VictoryPending);
        if (life == 1000)
        {
            Assert.AreEqual(1, host.FirstWinner);
            Assert.Greater(host.Log.FindIndex(e => e.Kind == OcgMsg.WinIntercepted), end);
            host.ContinueAfterVictory();
            Assert.AreEqual(1, host.Log.FindAll(e => e.Kind == OcgMsg.WinIntercepted).Count);
            Assert.AreEqual(defender ? 1 : 0, revivals);
        }
        Assert.IsTrue(host.AwaitingHuman, host.Error);
        Assert.AreEqual(OcgPromptKind.BattleCommand, host.Prompt.Kind);
    }

    static void ResolveBattlePrompts(OcgDuelHost host)
    {
        for (int i = 0; i < 30 && host.AwaitingHuman && host.Prompt.Kind != OcgPromptKind.BattleCommand; i++)
            host.Reply(DefaultSelect(host.Prompt));
        Assert.IsTrue(host.Log.Exists(e => e.Kind == OcgMsg.DamageStepEnd), host.Error);
    }

    [Test]
    public static void MadMachine_FullHostPlayout_NoScriptErrors()
    {
        Init();
        uint[] mmMain = {
            39901, 39901, 39902, 39902, 39903, 39903, 39903,
            39904, 39904, 39904, 39905, 39905, 39906, 39906,
            39910, 39910, 39912, 39912, 39912,
            79891, 79891, 79891, 79892, 79892, 79892,
            79893, 79893, 79894, 79894, 79894,
            99665, 99665, 99665, 99666, 99666, 99666,
            38033121, 38033121, 38033121, 38033121
        };
        uint[] mmExtra = { 39907, 39908, 39908, 39909, 39909, 39911, 39911, 39913 };
        uint[] oppMain = new uint[40];
        for (int i = 0; i < 40; i++) oppMain[i] = DMG;
        uint[] oppExtra = Array.Empty<uint>();

        var all = new List<uint>(mmMain);
        all.AddRange(mmExtra);
        all.AddRange(oppMain);
        var genders = OcgDuelHost.GenderTable(all, null);
        genders[(int)DMG] = OcgEraCards.GenderFemale;

        var hits = new List<TriggerHit>();
        using (var host = new OcgDuelHost(4242, new[] { mmMain, oppMain }, new[] { mmExtra, oppExtra }, 0, true, true,
            genders: genders, duelistCodes: new[] { 0, (int)DMG }))
        {
            host.StageNotified += (id, seat, vals) =>
            {
                hits.Add(new TriggerHit
                {
                    Id = id,
                    Seat = seat,
                    Doer = vals != null && vals.Length > 0 ? vals[0] : 0,
                    Counters = vals != null && vals.Length > 1 ? vals[1] : 0,
                    TargetCount = vals != null && vals.Length > 2 ? vals[2] : 0,
                    FirstTarget = vals != null && vals.Length > 4 ? vals[4] : 0
                });
            };
            for (int step = 0; step < 300 && !host.Finished && string.IsNullOrEmpty(host.Error); step++)
                host.Step();
            Assert.IsTrue(string.IsNullOrEmpty(host.Error), "OcgDuelHost error: " + host.Error);
        }
        Assert.IsEmpty(scriptErrors, string.Join("\n", scriptErrors));
        foreach (var h in hits)
            EraEventChecks.AssertDuelNotifyMatchesComPolarity(h.Id, h.Doer, h.FirstTarget);
    }
}
