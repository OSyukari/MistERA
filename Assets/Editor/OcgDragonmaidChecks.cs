using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels;
using MistEra.Duels.Ocg;
using NUnit.Framework;

// Per-card automated tests for all 11 ERA Lewd Dragonmaid Lua scripts (Mods/OcgScriptsEra/OcgScriptsEra/c*.lua).
// Verifies Master Rule overlay alt-Xyz Summon, Awakened bonuses, stored character persistence,
// StageNotify ("duel:<cardId>:<trigger>") AP polarity, and preset deck playout on OcgDuelHost.
public static class OcgDragonmaidChecks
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

    static readonly List<string> scriptErrors = new List<string>();
    static int serial;

    static void Init()
    {
        string projectRoot = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        string data = Path.Combine(projectRoot, "Data");
        OcgLibrary.InitializeDefault(data);
        string eraDir = Path.Combine(projectRoot, "Mods", "OcgScriptsEra", "Cards", "ERAOCG_nsfw");
        string ocgDir = Path.Combine(projectRoot, "Mods", "OcgScripts", "Cards", "OCG");
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraDir, "EraDragonmaid.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraDir, "EraSlaveTokens.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(ocgDir, "dragonmaid.json")));
        OcgLibrary.ScriptError -= OnScriptError;
        OcgLibrary.ScriptError += OnScriptError;
        scriptErrors.Clear();
    }

    static void OnScriptError(IntPtr duel, string text) { lock (scriptErrors) scriptErrors.Add(text); }

    static (OcgBoard board, List<TriggerHit> hits) RunScenario(string setupLua, Func<OcgPrompt, int, OcgReply?> decide, int maxSteps = 100)
    {
        Init();
        string name = "ocgdragonmaidchecks_" + System.Threading.Interlocked.Increment(ref serial) + ".lua";
        OcgLibrary.SetVirtualScript(name, setupLua);
        var hits = new List<TriggerHit>();
        var board = new OcgBoard();
        using (var duel = OcgDuel.Create(7000 + (uint)serial))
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

    const string GenderHeader = "EraGenderTable={[39785]=1,[39786]=1,[39787]=1,[39788]=1,[39789]=1,[39790]=1,[39791]=1,[16960120]=1,[42055234]=1,[88453933]=1,[15848542]=1,[32600024]=1,[12163590]=1,[40398073]=1,[76782778]=1,[13171876]=1,[49575521]=1,[48658295]=1}\n";

    [Test]
    public static void House_39785_AltXyzOverlayOppDragon_StoresIdentity_AndSummonsExtra()
    {
        // Opponent controls Blue-Eyes White Dragon (89631139, LIGHT Dragon).
        // P0 alt-Xyz Summons 39785 using opponent's 89631139 as overlay material (900 LP damage, Defense Position),
        // then activates ① to SS 39786 from Extra Deck.
        string lua = GenderHeader + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39785,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(39786,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(89631139,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        bool summoned = false;
        var (board, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!summoned)
                {
                    int idx = FindAct(p, 39785);
                    if (idx >= 0) { summoned = true; return p.Activate(idx); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int idx = FindAct(p, 39785);
                return idx >= 0 ? p.Chain(idx) : p.Pass();
            }
            return DefaultSelect(p);
        });

        Assert.AreEqual(7100, board.Players[0].LP, "900 LP damage");
        var house = FindMZone(board.Players[0], 39785);
        Assert.IsNotNull(house, "39785 should be on field");
        Assert.AreEqual(1, house.Overlay.Count, "39785 should have 1 overlay material");
        Assert.AreEqual(89631139u, house.CurrentCode, "Stored character identity should change CurrentCode to 89631139");
        Assert.AreEqual(89631139u, house.Overlay[0], "Overlay material should be the actual Blue-Eyes card, not a token");
        Assert.IsTrue((house.Position & 0xC) != 0, "Summoned in Defense Position");
        Assert.IsNotNull(FindMZone(board.Players[0], 39786), "① should SS 39786 from Extra Deck");
        Assert.IsTrue(HasHit(hits, "duel:39785:summon_other", out _), "summon_other event fired");
    }

    [Test]
    public static void Kitchen_39786_AwakenedOverlay_RevivesAndBattleBuffs()
    {
        // P0 controls Tinkhec (42055234, FIRE Dragon) and has Kitchen (16960120) in GY; P1 controls Blue-Eyes (3000 ATK).
        // P0 alt-Xyz Summons 39786 overlaying 42055234 (Awakened, 800 damage) -> ① revives 16960120 -> enters BP -> ② buffs Dragons +1000 & opp -1000.
        string lua = GenderHeader + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39786,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(42055234,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(16960120,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(89631139,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        int stage = 0;
        var (board, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (stage == 0)
                {
                    int idx = FindAct(p, 39786);
                    if (idx >= 0) { stage = 1; return p.Activate(idx); }
                }
                if (stage == 1) { stage = 2; return p.BattlePhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (stage == 2)
                {
                    int idx = FindAct(p, 39786);
                    if (idx >= 0) { stage = 3; return p.Activate(idx); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int idx = FindAct(p, 39786);
                return idx >= 0 ? p.Chain(idx) : p.Pass();
            }
            return DefaultSelect(p);
        });

        Assert.AreEqual(7200, board.Players[0].LP, "800 LP damage");
        var k = FindMZone(board.Players[0], 39786);
        Assert.IsNotNull(k, "39786 on field");
        Assert.AreEqual(2, k.Overlay.Count, "1 overlaid Tinkhec + 1 token from ②");
        Assert.AreEqual(3700, k.Attack, "2700 + 1000 Dragon buff");
        var revived = FindMZone(board.Players[0], 16960120);
        Assert.IsNotNull(revived, "① revived Kitchen Dragonmaid");
        Assert.AreEqual(1500, revived.Attack, "500 + 1000 Dragon buff");
        var opp = FindMZone(board.Players[1], 89631139);
        Assert.AreEqual(2000, opp.Attack, "Awakened ② reduced opp monster by 1000 ATK");
        Assert.IsTrue(HasHit(hits, "duel:39786:summon_self", out _), "summon_self fired");
        Assert.IsTrue(HasHit(hits, "duel:39786:feed", out _), "feed fired");
    }

    [Test]
    public static void Nurse_39789_Awakened_DrawsAndSummonsHighLevelDragonFromDeck()
    {
        // P0 controls Ernus (76782778, EARTH Dragon) + Chamber (32600024) and has Blue-Eyes (89631139, Lv8 Dragon) in Deck.
        // P0 alt-Xyz Summons 39789 overlaying Ernus (700 LP damage, Awakened) -> ① draws 1 -> ② adds +1 mat & SS Blue-Eyes from Deck!
        string lua = GenderHeader + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39789,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(76782778,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(32600024,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(89631139,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(16960120,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        int step = 0;
        var (board, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (step < 2)
                {
                    int idx = FindAct(p, 39789);
                    if (idx >= 0) { step++; return p.Activate(idx); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int idx = FindAct(p, 39789);
                return idx >= 0 ? p.Chain(idx) : p.Pass();
            }
            if (p.Kind == OcgPromptKind.SelectCard)
            {
                int be = FindCard(p, 89631139);
                return p.Select(new[] { be >= 0 ? be : 0 });
            }
            return DefaultSelect(p);
        });

        Assert.AreEqual(7300, board.Players[0].LP, "700 LP damage (Rank 7 x 100)");
        Assert.AreEqual(1, board.Players[0].Hand.Count, "① drew 1 card");
        var nurse = FindMZone(board.Players[0], 39789);
        Assert.IsNotNull(nurse);
        Assert.AreEqual(2, nurse.Overlay.Count, "Ernus overlaid + 1 token from ②");
        Assert.IsNotNull(FindMZone(board.Players[0], 89631139), "Awakened ② SS Lv8 non-Dragonmaid Dragon from Deck");
        Assert.IsTrue(HasHit(hits, "duel:39789:summon_self", out _));
        Assert.IsTrue(HasHit(hits, "duel:39789:feed", out _));
    }

    [Test]
    public static void Chamber_39788_PlacesContinuousAndCopiesDragonmaidNormalSpell()
    {
        // P0 controls Cehrmba (12163590, DARK Dragon), has 79690 (Continuous Spell) in hand, 78231355 (Hospitality) & 16960120 in GY.
        // Alt-Xyz 39788 (900 damage, Awakened) -> ① places 79690 face-up -> ② banishes Hospitality from GY to revive 16960120.
        string lua = GenderHeader + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39788,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(12163590,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(79690,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(78231355,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(16960120,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.ReloadFieldEnd()
";
        int step = 0;
        var (board, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (step < 2)
                {
                    int idx = FindAct(p, 39788);
                    if (idx >= 0) { step++; return p.Activate(idx); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int idx = FindAct(p, 39788);
                return idx >= 0 ? p.Chain(idx) : p.Pass();
            }
            if (p.Kind == OcgPromptKind.YesNo) return p.No();
            return DefaultSelect(p);
        });

        Assert.AreEqual(7100, board.Players[0].LP, "900 LP damage (Rank 9 x 100)");
        Assert.IsTrue(board.Players[0].SZone.Any(c => c != null && c.Code == 79690), "① placed 79690 face-up");
        Assert.IsTrue(board.Players[0].Removed.Any(c => c.Code == 78231355), "② banished Hospitality from GY");
        Assert.IsNotNull(FindMZone(board.Players[0], 16960120), "② copied Hospitality to SS Kitchen from GY");
        Assert.IsTrue(HasHit(hits, "duel:39788:feed", out _));
    }

    [Test]
    public static void SpellsAndTraps_79690_79691_99690_99691_WorkEndToEnd()
    {
        // Test 99691 (Morning Greeting from hand in Standby -> SS Kitchen + overlay into 39786 in Attack + 600 LP),
        // then 79690 (Nightly Service search + End Phase +1 mat & Attack),
        // then 99691 ② sets itself from GY when 79690 activates,
        // then 79691 (Nightly Reward in End Phase detaches 2 mats -> 600 burn + returns itself to hand).
        string lua = GenderHeader + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(99691,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(79690,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(79691,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(16960120,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(88453933,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39786,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        bool act79690 = false, ended = false, ep79690Done = false, skipChainOnce = false;
        var (board, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!act79690)
                {
                    int idx = FindAct(p, 79690);
                    if (idx >= 0) { act79690 = true; return p.Activate(idx); }
                }
                if (!ended) { ended = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                if (p.Player != 0) return p.Pass();
                if (skipChainOnce) { skipChainOnce = false; return p.Pass(); }
                int idx99691 = FindAct(p, 99691);
                if (idx99691 >= 0) return p.Chain(idx99691);
                int idx79690 = FindAct(p, 79690);
                if (idx79690 >= 0) { ep79690Done = true; skipChainOnce = true; return p.Chain(idx79690); }
                if (ep79690Done)
                {
                    int idx79691 = FindAct(p, 79691);
                    if (idx79691 >= 0) return p.Chain(idx79691);
                }
                return p.Pass();
            }
            return DefaultSelect(p);
        }, 120);

        Assert.AreEqual(8600, board.Players[0].LP, "99691 healed 600 LP");
        Assert.AreEqual(7400, board.Players[1].LP, "79691 detached 2 mats -> 600 burn");
        Assert.IsTrue(board.Players[0].Hand.Any(c => c.Code == 79691), "79691 ● 2+ returned itself to hand");
        Assert.IsTrue(board.Players[0].SZone.Any(c => c != null && c.Code == 99691), "99691 ② set itself from GY after 79690");
        Assert.IsTrue(HasHit(hits, "duel:99691:greeting", out _));
        Assert.IsTrue(HasHit(hits, "duel:79690:service", out _));
        Assert.IsTrue(HasHit(hits, "duel:79691:reward", out _));
    }

    [Test]
    public static void PresetDeck_EraDragonmaid_PlaysOutWithoutErrors()
    {
        Init();
        string presetPath = DeckCatalog.FindPreset(DuelCatalog.PresetRoot, "EraDragonmaid.json");
        var obj = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(presetPath));
        var m = new List<uint>();
        var e = new List<uint>();
        foreach (var x in (Newtonsoft.Json.Linq.JArray)obj["main"])
        {
            uint id = (uint)x["id"];
            int n = (int)x["copies"];
            Assert.IsTrue(OcgDuelHost.Supports(id), "Unsupported main card: " + id);
            for (int i = 0; i < n; i++) m.Add(id);
        }
        foreach (var x in (Newtonsoft.Json.Linq.JArray)obj["extra"])
        {
            uint id = (uint)x["id"];
            int n = (int)x["copies"];
            Assert.IsTrue(OcgDuelHost.Supports(id), "Unsupported extra card: " + id);
            for (int i = 0; i < n; i++) e.Add(id);
        }
        EraCatalogChecks.CheckMainDeck(m.Count, "EraDragonmaid");
        Assert.AreEqual(15, e.Count, "15 extra");
        uint[] main = m.ToArray(), extra = e.ToArray();
        var all = new List<uint>(main);
        all.AddRange(extra);
        var genders = OcgDuelHost.GenderTable(all, null);
        using (var host = new OcgDuelHost(39785, new[] { main, main }, new[] { extra, extra }, 0, true, true, genders: genders))
        {
            host.Level[0] = OcgBotLevel.Simple;
            host.Level[1] = OcgBotLevel.Simple;
            for (int i = 0; i < 200 && !host.Finished; i++) host.Step();
            Assert.IsNull(host.Error, "host error: " + host.Error);
        }
        Assert.IsEmpty(scriptErrors, string.Join("\n", scriptErrors));
    }

    [Test]
    public static void Parlor_Laundry_Ladys_And_Punishment_WorkCorrectly()
    {
        // Tests 39787 (Parlor), 39790 (Laundry), 39791 (Lady's), and 99690 (Nightly Punishment)
        string lua = GenderHeader + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39790,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(39791,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(49575521,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK) -- Nudyarl (WATER Dragon)
Debug.AddCard(48658295,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK) -- Lady's Dragonmaid (LIGHT Dragon)
Debug.AddCard(99690,0,0,LOCATION_SZONE,0,POS_FACEUP) -- Nightly Punishment
Debug.AddCard(39787,0,0,LOCATION_GRAVE,0,POS_FACEUP) -- Parlor in GY for Punishment
Debug.AddCard(16960120,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(89631139,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(89631139,1,1,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(89631139,1,1,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        bool s90 = false, s91 = false, e90 = false, ended = false;
        var (board, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!s90) { int i = FindAct(p, 39790); if (i >= 0) { s90 = true; return p.Activate(i); } }
                if (!s91) { int i = FindAct(p, 39791); if (i >= 0) { s91 = true; return p.Activate(i); } }
                if (!e90) { int i = FindAct(p, 39790); if (i >= 0) { e90 = true; return p.Activate(i); } }
                if (!ended) { ended = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                if (p.Player != 0) return p.Pass();
                foreach (uint code in new uint[] { 39791, 99690 })
                {
                    int i = FindAct(p, code);
                    if (i >= 0) return p.Chain(i);
                }
                return p.Pass();
            }
            return DefaultSelect(p);
        }, 120);

        // 8000 - 700 (39790) - 800 (39791) = 6500; 39790 ② self-destroyed (<=2 mats) -> GY!
        // End Phase: 99690 returns BOTH 39787 and 39790 from GY to Extra Deck -> +1200 LP = 7700!
        Assert.AreEqual(7700, board.Players[0].LP, "700 + 800 summon dmg, then +1200 LP from 99690 returning 2 Xyz");
        Assert.IsTrue(board.Players[1].Removed.Any(c => c.Code == 89631139), "39791 ① banished 1 opp monster");
        Assert.IsTrue(board.Players[0].Extra.Any(c => c.Code == 39787) && board.Players[0].Extra.Any(c => c.Code == 39790),
            "99690 returned both Dragonmaid Xyz from GY to Extra Deck");
        Assert.IsTrue(HasHit(hits, "duel:39790:summon_self", out _));
        Assert.IsTrue(HasHit(hits, "duel:39790:feed", out _));
        Assert.IsTrue(HasHit(hits, "duel:39791:summon_self", out _));
        Assert.IsTrue(HasHit(hits, "duel:99690:punish", out _));
    }

    [Test]
    public static void Catalog_Localization_And_Events_AreValid()
    {
        var catalog = DuelCatalog.Current;
        var deck = catalog.FromJson(File.ReadAllText(DeckCatalog.FindPreset(DuelCatalog.PresetRoot, "EraDragonmaid.json")));
        EraCatalogChecks.CheckMainDeck(deck.data.Where(c => c.recipe == null).Sum(c => c.copies), "EraDragonmaid");
        Assert.AreEqual(15, deck.data.Where(c => c.recipe != null).Sum(c => c.copies), "EraDragonmaid extra deck");
        var members = deck.data.Where(c => catalog.Module(c.id) == "EraDragonmaid" && c.type != "Token").ToArray();
        Assert.AreEqual(11, members.Length, "EraDragonmaid member count");
        foreach (var card in members)
        {
            Assert.Greater(card.copies, 0, card.name);
            Assert.IsFalse(string.IsNullOrWhiteSpace(card.desc), card.name);
            CollectionAssert.Contains(card.tags, "E.R.A");
            CollectionAssert.Contains(card.tags, "Dragonmaid");
        }
        var ev = new EraEventChecks();
        ev.EventHasOneValidatedRequestAndBothOutcomePaths();
        ev.DuelEventSexComBodyPartScopesAreValid();
        EraCatalogChecks.Run();
        DuelNameChecks.Run();
        string root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        string evDir = Path.Combine(root, "Mods", "OcgScriptsEra", "Events", "Sex", "EraDuel_nsfw");
        var evDoc = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(evDir, "EraDragonmaid_Events.json")));
        var locDoc = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(evDir, "EraDragonmaid_Events_loc.json")))["Dictionary"]["Entries"];
        var list = (Newtonsoft.Json.Linq.JArray)evDoc["Events"]["list"];
        Assert.AreEqual(26, list.Count, "26 EraDragonmaid events");
        foreach (var e in list)
        {
            Assert.AreEqual("OnDuelEffect", (string)e["trigger"], (string)e["ID"]);
            foreach (var node in e["events"])
            {
                string key = (string)node["line"];
                if (string.IsNullOrEmpty(key)) continue;
                Assert.IsNotEmpty((string)locDoc["zh-cn"][key], key);
                Assert.IsNotEmpty((string)locDoc["en-us"][key], key);
                Assert.IsFalse(System.Text.RegularExpressions.Regex.IsMatch((string)locDoc["zh-cn"][key], @"[\u3041-\u3096\u30a1-\u30fa]"), key);
            }
        }
    }
}
