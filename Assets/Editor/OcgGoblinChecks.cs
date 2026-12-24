using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Newtonsoft.Json;
using MistEra.Duels;
using MistEra.Duels.Ocg;
using NUnit.Framework;

// Per-card automated tests for all 13 ERA Goblin Lua scripts (Data/OcgScriptsEra/c*.lua).
// Verifies Master Rule mechanics, Xyz Material Tokens (100050), persistent slave monsters (100051-100067),
// stored character persistence, and StageNotify ("duel:<cardId>:<trigger>") doer/receiver payloads.
public static class OcgGoblinChecks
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
        string data = Path.Combine(Directory.GetParent(UnityEngine.Application.dataPath).FullName, "Data");
        OcgLibrary.InitializeDefault(data);
        string eraDir = Path.Combine(Directory.GetParent(data).FullName, "Mods", "OcgScriptsEra", "Cards", "ERAOCG_nsfw");
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraDir, "EraGoblin.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraDir, "EraSlaveTokens.json")));
        OcgLibrary.ScriptError -= OnScriptError;
        OcgLibrary.ScriptError += OnScriptError;
        scriptErrors.Clear();
    }

    static void OnScriptError(IntPtr duel, string text) { lock (scriptErrors) scriptErrors.Add(text); }

    // Runs a scripted scenario, answering prompts with `decide` and collecting all Stage.Notify("duel:...") hits.
    static (OcgBoard board, List<TriggerHit> hits) RunScenario(string setupLua, Func<OcgPrompt, int, OcgReply?> decide, int maxSteps = 80)
    {
        Init();
        string name = "ocggoblinchecks_" + System.Threading.Interlocked.Increment(ref serial) + ".lua";
        OcgLibrary.SetVirtualScript(name, setupLua);
        var hits = new List<TriggerHit>();
        var board = new OcgBoard();
        using (var duel = OcgDuel.Create(1000 + (uint)serial))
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
                            Frame = vals.Count > 5 ? vals[5] : 0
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

    static int FindSp(OcgPrompt p, uint code)
    {
        for (int i = 0; i < p.SpSummonable.Count; i++) if (p.SpSummonable[i].Code == code) return i;
        return -1;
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

    static OcgCardInfo FindMZone(OcgPlayerBoard pb, uint code)
    {
        foreach (var c in pb.MZone) if (c != null && c.Code == code) return c;
        return null;
    }

    static OcgCardInfo FindInList(List<OcgCardInfo> list, uint code)
    {
        foreach (var c in list) if (c != null && c.Code == code) return c;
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

    const string GenderHeader = "EraGenderTable={[39650]=2,[39651]=2,[39652]=2,[39653]=2,[59650]=2,[59651]=2,[59652]=1,[59655]=1,[66676]=1,[14558127]=1,[72270339]=1}\n";

    [Test]
    public static void Goblin_39650_AmbushSquad()
    {
        // ① Quick SS from hand when opp controls female; ② destroyed -> SS other Goblin + weaken opp female
        string lua = GenderHeader + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39650,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(39651,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39652,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(53129443,0,0,LOCATION_HAND,0,POS_FACEDOWN) -- Dark Hole
Debug.AddCard(14558127,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39651,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool summoned = false, holed = false;
        var (board, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!summoned) { int i = FindAct(p, 39650); Assert.GreaterOrEqual(i, 0, "39650 hand Quick SS offered"); summoned = true; return p.Activate(i); }
                if (!holed) { int i = FindAct(p, 53129443); Assert.GreaterOrEqual(i, 0, "Dark Hole offered"); holed = true; return p.Activate(i); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                if (!holed) return p.Pass();
                int i = FindAct(p, 39650);
                return i >= 0 ? p.Chain(i) : p.Pass();
            }
            return DefaultSelect(p);
        });
        Assert.IsTrue(summoned && holed, "39650 summoned then destroyed");
        Assert.IsNotNull(FindMZone(board.Players[0], 39651) ?? FindMZone(board.Players[0], 39652), "39650 ② summoned another Goblin from Deck");
    }

    [Test]
    public static void Goblin_39651_HypnosisSquad()
    {
        // ① On Normal Summon SS Goblin from GY; ② End Phase steals opp female (ATK <= Goblin total) + capture event
        string lua = GenderHeader + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39651,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(39650,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(39652,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(14558127,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39652,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool ns = false, ended = false;
        var (board, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!ns) { ns = true; return p.Summon(0); }
                if (!ended) { ended = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int i = FindAct(p, 39651);
                return i >= 0 ? p.Chain(i) : p.Pass();
            }
            return DefaultSelect(p);
        });
        Assert.IsNotNull(FindMZone(board.Players[0], 39650), "39651 ① revived 39650 from GY");
        Assert.IsNotNull(FindMZone(board.Players[0], 14558127), "39651 ② stole opp female at End Phase");
        Assert.IsTrue(HasHit(hits, "duel:39651:capture", out var h), "duel:39651:capture fired");
        Assert.AreEqual(39651, h.Doer);
        Assert.AreEqual(14558127, h.FirstTarget);
    }

    [Test]
    public static void Goblin_39652_TrainingSquad()
    {
        // ① Steal opp female + equip self + train event; ③ return to hand -> transform into persistent slave + search Goblin + transform event
        string lua = GenderHeader + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39652,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39650,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(66676,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39650,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        int acts = 0;
        var (board, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int i = FindAct(p, 39652);
                if (i >= 0 && acts < 2) { acts++; return p.Activate(i); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return DefaultSelect(p);
        });
        Assert.AreEqual(2, acts, "39652 ① train then ③ transform both activated");
        var slave = FindMZone(board.Players[0], 100051);
        Assert.IsNotNull(slave, "66676 Spellcaster transformed into 100051 slave");
        Assert.AreEqual(66676u, slave.CurrentCode, "slave displays stored character 66676");
        Assert.IsNotNull(FindInList(board.Players[0].Hand, 39652), "39652 returned to hand");
        Assert.IsNotNull(FindInList(board.Players[0].Hand, 39650), "39652 ③ searched 39650");
        Assert.IsTrue(HasHit(hits, "duel:39652:train", out var t1) && t1.Doer == 39652 && t1.FirstTarget == 66676, "train event");
        Assert.IsTrue(HasHit(hits, "duel:39652:transform", out var t2) && t2.Doer == 39652 && t2.FirstTarget == 66676, "transform event");
    }

    [Test]
    public static void Goblin_39653_PickpocketSquad()
    {
        // ① Reveal in hand -> send to GY + search Goblin card; ② battle female -> negate attack + disable + stop event
        string lua = GenderHeader + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39653,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(39653,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(79651,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(14558127,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39650,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool searched = false, enteredBp = false, attacked = false;
        var (board, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!searched) { int i = FindAct(p, 39653); Assert.GreaterOrEqual(i, 0, "39653 ① hand search"); searched = true; return p.Activate(i); }
                if (!enteredBp) { enteredBp = true; return p.BattlePhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!attacked && p.Attackers.Count > 0) { attacked = true; return p.Attack(0); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int i = FindAct(p, 39653);
                return i >= 0 ? p.Chain(i) : p.Pass();
            }
            return DefaultSelect(p);
        });
        Assert.IsNotNull(FindInList(board.Players[0].Hand, 79651), "39653 ① searched 79651");
        Assert.IsNotNull(FindInList(board.Players[0].Grave, 39653), "39653 ① sent self to GY");
        Assert.IsTrue(HasHit(hits, "duel:39653:stop", out var h) && h.Doer == 39653 && h.FirstTarget == 14558127 && h.Counters == 0, "39653 ② first stop event has Counters == 0");
    }

    [Test]
    public static void Goblin_39653_StopBranchesOnPantiesState()
    {
        // Two 39653s attack the same female in one Battle Phase: first battle emits Counters==0 (L148-150),
        // second battle sees ERA_FLAG_NO_PANTIES already set and emits Counters==1 (L152-154).
        string lua = GenderHeader + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39653,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39653,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(14558127,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39650,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool enteredBp = false;
        int attacks = 0;
        var (_, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!enteredBp) { enteredBp = true; return p.BattlePhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (attacks < 2 && p.Attackers.Count > 0) { attacks++; return p.Attack(0); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int i = FindAct(p, 39653);
                return i >= 0 ? p.Chain(i) : p.Pass();
            }
            return DefaultSelect(p);
        });
        var stops = hits.FindAll(h => h.Id == "duel:39653:stop");
        Assert.AreEqual(2, stops.Count, "39653 ② fired twice on same female");
        Assert.AreEqual(0, stops[0].Counters, "first theft emits Counters==0 (服状 == 0)");
        Assert.AreEqual(1, stops[1].Counters, "repeat battle emits Counters==1 (服状 != 0)");

        // Verify EraDuel_39653_stop routes cleanly to L148-150 vs L152-154 with no cross-branch bleed.
        var dir = Path.Combine(UnityEngine.Application.dataPath, "..", "Mods", "OcgScriptsEra", "Events", "Sex", "EraDuel_nsfw");
        var evs = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(dir, "EraGoblin_Events.json")))["Events"]["list"];
        var loc = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(dir, "EraGoblin_Events_loc.json")))["Dictionary"]["Entries"];
        Newtonsoft.Json.Linq.JToken stopEv = null;
        foreach (var e in evs) if ((string)e["ID"] == "EraDuel_39653_stop") { stopEv = e; break; }
        Assert.IsNotNull(stopEv);
        var nodes = new Dictionary<string, Newtonsoft.Json.Linq.JToken>();
        foreach (var n in stopEv["events"]) nodes[(string)n["label"]] = n;
        Assert.AreEqual("stage", (string)nodes["start"]["nextEntryLabel"]);
        var stageOpts = nodes["stage"]["options"];
        Assert.AreEqual("duelCounters", (string)stageOpts[0]["self_chara_conditions"][0]["parameters"][1]);
        Assert.AreEqual("1", (string)stageOpts[0]["self_chara_conditions"][0]["parameters"][2]);
        Assert.IsNull(stageOpts[1]["self_chara_conditions"]);
        Assert.AreEqual("resolve", (string)stageOpts[0]["Results"][0]["arguments"][1]);
        Assert.AreEqual("start_148", (string)stageOpts[1]["Results"][0]["arguments"][1]);
        Assert.AreEqual("ed_39653_stop_L148", (string)nodes["start_148"]["line"]);
        Assert.AreEqual("resolve", (string)nodes["start_148"]["nextEntryLabel"]);
        foreach (var lang in new[] { "zh-cn", "en-us" })
            Assert.IsNotEmpty((string)loc[lang]["ed_39653_stop_L148"], lang + ":ed_39653_stop_L148");

        var resOpts = nodes["resolve"]["options"];
        Assert.IsTrue((bool?)resOpts[0]["apSilent"] == true, "39653_stop silent AP");
        Assert.AreEqual("stage_after", (string)resOpts[0]["apSuccessLabel"]);
        Assert.AreEqual("stage_after", (string)resOpts[0]["apFailureLabel"]);
        Assert.AreEqual("stage_after", (string)resOpts[1]["Results"][0]["arguments"][1]);

        var afterOpts = nodes["stage_after"]["options"];
        Assert.AreEqual("duelCounters", (string)afterOpts[0]["self_chara_conditions"][0]["parameters"][1]);
        Assert.AreEqual("1", (string)afterOpts[0]["self_chara_conditions"][0]["parameters"][2]);
        Assert.IsNull(afterOpts[1]["self_chara_conditions"]);

        void CheckBranch(string startLabel, string[] expectedKeys)
        {
            string cur = startLabel;
            foreach (var key in expectedKeys)
            {
                Assert.AreEqual(key, (string)nodes[cur]["line"]);
                Assert.AreEqual("resolve", (string)nodes[cur]["UISpec"]?["portraitFromAP"], cur + " portraitFromAP");
                foreach (var lang in new[] { "zh-cn", "en-us" })
                    Assert.IsNotEmpty((string)loc[lang][key], lang + ":" + key);
                cur = (string)nodes[cur]["nextEntryLabel"];
            }
            Assert.AreEqual("completed", cur);
        }
        CheckBranch((string)afterOpts[1]["Results"][0]["arguments"][1], new[] { "ed_39653_stop_L149", "ed_39653_stop_L150" });
        CheckBranch((string)afterOpts[0]["Results"][0]["arguments"][1], new[] { "ed_39653_stop_L152", "ed_39653_stop_L153", "ed_39653_stop_L154" });

        bool flushed = false;
        foreach (var r in nodes["completed"]["Results"])
            if ((string)r["Type"] == "FlushAPReport" && (string)r["arguments"][0] == "resolve") flushed = true;
        Assert.IsTrue(flushed, "39653_stop completed must FlushAPReport(resolve)");
    }

    [Test]
    public static void Goblin_UnblockedRoutesNarrationAndEligibility()
    {
        var dir = Path.Combine(UnityEngine.Application.dataPath, "..", "Mods", "OcgScriptsEra", "Events", "Sex", "EraDuel_nsfw");
        var evs = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(dir, "EraGoblin_Events.json")))["Events"]["list"];
        var loc = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(dir, "EraGoblin_Events_loc.json")))["Dictionary"]["Entries"];
        var byId = new Dictionary<string, Newtonsoft.Json.Linq.JToken>();
        foreach (var e in evs) byId[(string)e["ID"]] = e;

        var expectedChains = new Dictionary<string, string[]>
        {
            ["EraDuel_39650_weaken"] = new[] { "ed_39650_weaken_L219", "ed_39650_weaken_L220", "ed_39650_weaken_L221" },
            ["EraDuel_39651_capture"] = new[] { "ed_39651_capture_L182", "ed_39651_capture_L183", "ed_39651_capture_L184", "ed_39651_capture_L186" },
            ["EraDuel_39652_train"] = new[] { "ed_39652_train_L215" },
            ["EraDuel_39652_reaction"] = new[] { "ed_39652_reaction_L190" },
            ["EraDuel_39652_transform"] = new[] { "ed_39652_transform_L227", "ed_39652_transform_L228", "ed_39652_transform_L229", "ed_39652_transform_L230", "ed_39652_transform_L231" },
            ["EraDuel_59650_summon"] = new[] { "ed_59650_summon_L207" },
            ["EraDuel_59650_attack"] = new[] { "ed_59650_attack_L265", "ed_59650_attack_L266" },
            ["EraDuel_59650_stench"] = new[] { "ed_59650_stench_L243" },
            ["EraDuel_59651_equip"] = new[] { "ed_59651_equip_L203" },
            ["EraDuel_59652_summon"] = new[] { "ed_59652_summon_L217" },
            ["EraDuel_59652_birth"] = new[] { "ed_59652_birth_L238" },
            ["EraDuel_59652_attach"] = new[] { "ed_59652_attach_L255" },
            ["EraDuel_59652_boost"] = new[] { "ed_59652_boost_L276", "ed_59652_boost_L277" },
            ["EraDuel_66676_levelTwo"] = new[] { "ed_66676_levelTwo_L170" },
            ["EraDuel_79651_den"] = new[] { "ed_79651_den_L140" },
            ["EraDuel_79652_crown"] = new[] { "ed_79652_crown_L127" },
            ["EraDuel_79653_recover"] = new[] { "ed_79653_recover_L259" },
        };

        var kana = new System.Text.RegularExpressions.Regex(@"[\u3040-\u309F\u30A0-\u30FF]");
        var ph = new System.Text.RegularExpressions.Regex(@"\$[^$]+\$");
        foreach (var pair in expectedChains)
        {
            Assert.IsTrue(byId.TryGetValue(pair.Key, out var ev), pair.Key);
            var nodes = new Dictionary<string, Newtonsoft.Json.Linq.JToken>();
            foreach (var n in ev["events"]) nodes[(string)n["label"]] = n;
            string cur = "start";
            var actual = new List<string>();
            var visited = new HashSet<string>();
            while (cur != "completed")
            {
                Assert.IsTrue(visited.Add(cur), $"{pair.Key}: cycle at {cur}");
                var node = nodes[cur];
                var line = (string)node["line"];
                if (!string.IsNullOrEmpty(line)) actual.Add(line);
                if (node["options"] != null)
                {
                    var opt0 = node["options"][0];
                    if ((bool?)opt0["apSilent"] == true)
                    {
                        bool hasFlush = false;
                        bool hasPortrait = false;
                        foreach (var n in ev["events"])
                        {
                            if ((string)n["UISpec"]?["portraitFromAP"] == cur) hasPortrait = true;
                            if (n["Results"] != null)
                                foreach (var r in n["Results"])
                                    if ((string)r["Type"] == "FlushAPReport" && (string)r["arguments"][0] == cur) hasFlush = true;
                        }
                        Assert.IsTrue(hasFlush, $"{pair.Key}: missing FlushAPReport({cur})");
                        if (!(pair.Key == "EraDuel_59652_birth" && cur == "resolve"))
                            Assert.IsTrue(hasPortrait, $"{pair.Key}: missing portraitFromAP({cur})");
                    }
                    cur = (string)opt0["apSuccessLabel"];
                }
                else
                {
                    cur = (string)node["nextEntryLabel"];
                }
            }
            CollectionAssert.AreEqual(pair.Value, actual, pair.Key);
            foreach (var key in actual)
            {
                string zh = (string)loc["zh-cn"][key];
                string en = (string)loc["en-us"][key];
                Assert.IsNotEmpty(zh, "zh-cn:" + key);
                Assert.IsNotEmpty(en, "en-us:" + key);
                Assert.IsFalse(kana.IsMatch(zh), "Japanese kana in zh-cn:" + key);
                var zhPh = new HashSet<string>(); foreach (System.Text.RegularExpressions.Match m in ph.Matches(zh)) zhPh.Add(m.Value);
                var enPh = new HashSet<string>(); foreach (System.Text.RegularExpressions.Match m in ph.Matches(en)) enPh.Add(m.Value);
                CollectionAssert.AreEquivalent(zhPh, enPh, "placeholders mismatch for " + key);
            }
        }

        // Eligibility check: defined actor passes, generated-only pair/solo fails.
        var oldControl = scr_System_CentralControl.current;
        var oldSerializer = scr_System_Serializer.current;
        var oldCampaign = scr_System_CampaignManager.current;
        var host = new UnityEngine.GameObject("Goblin eligibility check");
        host.SetActive(false);
        var actors = new Dictionary<int, Character_Trainable>();
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        try
        {
            scr_System_CentralControl.current = host.AddComponent<scr_System_CentralControl>();
            var campaign = scr_System_CampaignManager.current = host.AddComponent<scr_System_CampaignManager>();
            typeof(scr_System_CampaignManager).GetField("map", fields).SetValue(campaign, new Map_Instance());
            typeof(scr_System_CampaignManager).GetField("Index_referenceID", fields).SetValue(campaign, actors);
            scr_System_Serializer.current = host.AddComponent<scr_System_Serializer>();
            var master = scr_System_Serializer.current.MasterList = new MasterList();
            master.BodyPartBases = JsonConvert.DeserializeObject<Index_BodyPartBase>(@"{
                'BodyPart_Base':[{'id':'core','internalID':['vagina','penis','breast','arm']}],
                'BodyInternal_Base':[{'id':'vagina','tags':['vagina']},{'id':'penis','tags':['penis']},{'id':'breast','tags':['breast']},{'id':'arm','tags':['arm']}] }");
            master.BodyPartBases.RegisterAllID(new List<string>());
            Character_Trainable MakeActor(int id, bool male, bool temp)
            {
                var actor = UnityEngine.ScriptableObject.CreateInstance<Character_Trainable>();
                actors.Add(id, actor);
                typeof(Character_Trainable).GetField("referenceID", fields).SetValue(actor, id);
                actor.Appearance = male ? Humanoid_GenderAppearance.Male : Humanoid_GenderAppearance.Female;
                actor.Template = new CharaTrainableTemplate { Appearance = actor.Appearance };
                typeof(Character_Trainable).GetField("Portrait", fields).SetValue(actor, new PortraitManager());
                actor.isTemporaryActor = temp;
                _ = actor.Stats;
                string internals = male
                    ? "[{'baseID':'penis'},{'baseID':'arm'}]"
                    : "[{'baseID':'vagina'},{'baseID':'breast'},{'baseID':'arm'}]";
                actor.Body = JsonConvert.DeserializeObject<Character_Body>("{'body':[{'baseID':'core','internals':" + internals + "}]}");
                return actor;
            }
            var goblin = MakeActor(101, true, true);
            var definedFemale = MakeActor(102, false, false);
            var tempFemale = MakeActor(103, false, true);
            var roster = new EraDuelRoster();
            var gate = typeof(EraDuelEvents).GetMethod("Eligible", BindingFlags.NonPublic | BindingFlags.Static);
            var pairOk = new Dictionary<string, List<Character_Trainable>>
            {
                ["duelSource"] = new List<Character_Trainable> { goblin },
                ["duelTargets"] = new List<Character_Trainable> { definedFemale },
                ["duelOpponent"] = new List<Character_Trainable> { definedFemale }
            };
            var pairTemp = new Dictionary<string, List<Character_Trainable>>
            {
                ["duelSource"] = new List<Character_Trainable> { goblin },
                ["duelTargets"] = new List<Character_Trainable> { tempFemale },
                ["duelOpponent"] = new List<Character_Trainable> { tempFemale }
            };
            foreach (var (card, trig) in new[] {
                (39650, "weaken"), (39651, "capture"), (39652, "train"), (39652, "reaction"), (39652, "transform"),
                (39653, "stop"), (59650, "summon"), (59650, "attack"), (59650, "stench"), (59651, "equip"),
                (59652, "summon"), (59652, "birth"), (59652, "attach"), (59652, "boost"),
                (59655, "summon"), (59655, "attach"), (59655, "reaction"),
                (66676, "summon"), (66676, "levelTwo"), (66676, "synchro"),
                (79651, "den"), (79652, "crown"), (79653, "shield"), (79653, "recover"), (79653, "reaction") })
            {
                Assert.IsTrue((bool)gate.Invoke(null, new object[] { card, trig, pairOk, roster }), $"eligible {card}:{trig}");
                Assert.IsFalse((bool)gate.Invoke(null, new object[] { card, trig, pairTemp, roster }), $"ineligible temp {card}:{trig}");
            }
        }
        finally
        {
            scr_System_CentralControl.current = oldControl;
            scr_System_Serializer.current = oldSerializer;
            scr_System_CampaignManager.current = oldCampaign;
            foreach (var actor in actors.Values) UnityEngine.Object.DestroyImmediate(actor);
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    [Test]
    public static void Goblin_59650_EndPhaseReactsToCaptiveThenField()
    {
        string lua = GenderHeader + @"
EraGenderTable[64257161]=1
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(59650,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(39651,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(64257161,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(14558127,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(72270339,1,1,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(39650,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool summoned = false, ended = false;
        var (_, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!summoned) return p.BattlePhase();
                if (ended) return null;
                ended = true;
                return p.EndPhase();
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (summoned) return p.Main2();
                summoned = true;
                return p.Activate(FindAct(p, 59650));
            }
            if (p.Kind == OcgPromptKind.SelectCard)
                return p.Select(new[] { Math.Max(FindCard(p, 39651), FindCard(p, 14558127)) });
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return DefaultSelect(p);
        });
        var reactions = hits.FindAll(h => h.Id.StartsWith("duel:59650:", StringComparison.Ordinal));
        Assert.IsTrue(ended);
        Assert.AreEqual(4, reactions.Count, string.Join(", ", reactions.ConvertAll(h => h.Id + "/" + h.FirstTarget)));
        Assert.IsTrue(reactions.TrueForAll(h => h.Doer == 59650 && h.TargetCount == 1));
        Assert.AreEqual("duel:59650:summon", reactions[0].Id);
        Assert.AreEqual(14558127, reactions[0].FirstTarget);
        Assert.AreEqual("duel:59650:equip", reactions[1].Id);
        Assert.AreEqual(14558127, reactions[1].FirstTarget);
        CollectionAssert.AreEquivalent(new[] { 64257161, 72270339 },
            reactions.FindAll(h => h.Id == "duel:59650:stench").ConvertAll(h => h.FirstTarget));
    }

    [Test]
    public static void Goblin_59650_GoblinAlpha()
    {
        // ① Battle Phase Quick SS from Extra Deck + equip opp female + equip event; ② forces female DEF + burn on DEF attack
        string lua = GenderHeader + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39650,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39651,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(59650,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(39652,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(14558127,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(66676,1,1,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(39650,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool bp = false, summoned = false, attacked = false;
        var (board, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!bp) { bp = true; return p.BattlePhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!summoned) { int i = FindAct(p, 59650); Assert.GreaterOrEqual(i, 0, "59650 Battle Phase SS offered"); summoned = true; return p.Activate(i); }
                if (!attacked && p.Attackers.Count > 0) { attacked = true; return p.Attack(0); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return DefaultSelect(p);
        });
        Assert.IsNotNull(FindMZone(board.Players[0], 59650), "59650 summoned to MZone");
        Assert.IsTrue(HasHit(hits, "duel:59650:summon", out var eq) && eq.Doer == 59650 && eq.FirstTarget == 14558127, "59650 summon notice event");
        Assert.Less(board.Players[1].LP, 8000, "59650 ② inflicted battle damage on DEF attack");
        Assert.IsTrue(HasHit(hits, "duel:59650:attack", out _), "59650 ② attack event");
    }

    [Test]
    public static void Goblin_59651_GoblinsCrowd()
    {
        // ① SS 2 Lv<=4 Goblins from GY; ③ End Phase equip opp female + copy ATK + equip event
        string lua = GenderHeader + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(59651,0,0,LOCATION_MZONE,5,POS_FACEUP_ATTACK)
Debug.AddCard(39650,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(39651,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(39652,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(72270339,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK) -- Diabellstar 2500 ATK
Debug.AddCard(39650,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool revived = false, ended = false;
        var (board, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!revived) { int i = FindAct(p, 59651); Assert.GreaterOrEqual(i, 0, "59651 ① revive 2 offered"); revived = true; return p.Activate(i); }
                if (!ended) { ended = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int i = FindAct(p, 59651);
                return i >= 0 ? p.Chain(i) : p.Pass();
            }
            return DefaultSelect(p);
        });
        Assert.IsNotNull(FindMZone(board.Players[0], 39650), "59651 ① revived 39650");
        Assert.IsNotNull(FindMZone(board.Players[0], 39651), "59651 ① revived 39651");
        var crowd = FindMZone(board.Players[0], 59651);
        Assert.AreEqual(2500, crowd.Attack, "59651 ③ ATK became equipped Diabellstar's 2500");
        Assert.IsTrue(HasHit(hits, "duel:59651:equip", out var eq) && eq.Doer == 59651 && eq.FirstTarget == 72270339, "59651 ③ equip event");
    }

    [Test]
    public static void Goblin_59652_PrincessGoblin()
    {
        // Alt-summon + ① detach 100050 (vanishes!) search + ② BP destroy opp Male +1 token + ③ EP +1 token & +300 ATK
        string lua = GenderHeader + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39650,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39651,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(59652,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(39652,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(14558127,1,1,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(39653,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK) -- opp Male
Debug.AddCard(39650,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool summoned = false, searched = false, bp = false, ep = false;
        var (board, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!summoned) { int i = FindAct(p, 59652); Assert.GreaterOrEqual(i, 0, "59652 alt-summon offered"); summoned = true; return p.Activate(i); }
                if (!searched) { int i = FindAct(p, 59652); Assert.GreaterOrEqual(i, 0, "59652 ① detach search offered"); searched = true; return p.Activate(i); }
                if (!bp) { bp = true; return p.BattlePhase(); }
                if (!ep) { ep = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand) return p.Main2();
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int i = FindAct(p, 59652);
                return i >= 0 ? p.Chain(i) : p.Pass();
            }
            return DefaultSelect(p);
        });
        var pr = FindMZone(board.Players[0], 59652);
        Assert.IsNotNull(pr, "59652 on field");
        Assert.AreEqual(14558127u, pr.CurrentCode, "59652 stored 14558127");
        Assert.AreEqual(2, pr.Overlay.Count, "1 detached (vanished), +1 from BP attach, +1 from EP boost = 2");
        Assert.IsNull(FindInList(board.Players[0].Grave, 100050), "detached 100050 vanished, not in GY");
        Assert.AreEqual(2400, pr.Attack, "59652 gained +300 ATK at End Phase");
        Assert.IsTrue(HasHit(hits, "duel:59652:summon", out var sm) && sm.FirstTarget == 14558127, "59652 alt-Xyz summon event");
        Assert.IsTrue(HasHit(hits, "duel:59652:birth", out _), "birth event");
        Assert.IsTrue(HasHit(hits, "duel:59652:attach", out var att) && att.Doer == 39653 && att.FirstTarget == 14558127, "attach event: opp Male -> stored female");
        Assert.IsTrue(HasHit(hits, "duel:59652:boost", out var bst) && bst.Doer == 39651 && bst.FirstTarget == 14558127, "boost event: Male Goblin -> stored female");
    }

    [Test]
    public static void Goblin_59655_DiabellGoblinRiders()
    {
        // Alt-summon over Diabellstar (72270339) + ② EP send Sinful Spoils (79653) & attach 100050
        string lua = GenderHeader + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39650,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(59655,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(79653,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(72270339,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK) -- opp Diabellstar
Debug.AddCard(39650,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool summoned = false, ended = false;
        var (board, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!summoned) { int i = FindAct(p, 59655); Assert.GreaterOrEqual(i, 0, "59655 alt-summon over opp Diabellstar"); summoned = true; return p.Activate(i); }
                if (!ended) { ended = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int i = FindAct(p, 59655);
                return i >= 0 ? p.Chain(i) : p.Pass();
            }
            return DefaultSelect(p);
        });
        var riders = FindMZone(board.Players[0], 59655);
        Assert.IsNotNull(riders, "59655 summoned");
        Assert.AreEqual(72270339u, riders.CurrentCode, "59655 stored Diabellstar");
        Assert.AreEqual(2, riders.Overlay.Count, "1 from alt-summon + 1 from EP Sinful Spoils send");
        Assert.IsNotNull(FindInList(board.Players[0].Grave, 79653), "79653 sent from Deck to GY");
        Assert.IsTrue(HasHit(hits, "duel:59655:summon", out var sm) && sm.FirstTarget == 72270339, "59655 alt-Xyz summon event");
        Assert.IsTrue(HasHit(hits, "duel:59655:attach", out var att) && att.Doer == 39650 && att.FirstTarget == 72270339, "59655 attach event: Male Goblin -> Diabellstar");
        Assert.AreEqual(1, att.Counters, "End Phase uses the stored rider dialogue");
        Assert.IsTrue(HasHit(hits, "duel:59655:reaction", out var rx) && rx.FirstTarget == 72270339, "59655 End Phase reaction event");
    }

    [Test]
    public static void Goblin_59655_StandardXyzInheritsMaterialOrDefaultsToDiabellstar()
    {
        // Standard 2x Lv7 Xyz Summon using Diabellze (53765052) + generic Lv7 binds 59655 to Diabellze.
        string luaDiabellze = @"
EraGenderTable={[53765052]=1,[59655]=1,[46986414]=2}
EraCharacterTable={[53765052]=true,[72270339]=true}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(53765052,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(46986414,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(59655,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(39650,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
Era.InstallMaterialEvents()";
        bool xyz1 = false;
        var (board1, _) = RunScenario(luaDiabellze, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!xyz1)
                {
                    int i = FindSp(p, 59655);
                    Assert.GreaterOrEqual(i, 0, "59655 standard Xyz Summon offered");
                    xyz1 = true;
                    return p.SpSummon(i);
                }
                return null;
            }
            return DefaultSelect(p);
        });
        var riders1 = FindMZone(board1.Players[0], 59655);
        Assert.IsNotNull(riders1, "59655 standard Xyz Summoned with Diabellze");
        Assert.AreEqual(53765052u, riders1.CurrentCode, "59655 bound to used Diabellze material");

        // Standard 2x Lv7 Xyz Summon using 2 non-character Lv7s leaves 59655 at its printed code (defaults to Diabellstar via eraLinks).
        string luaDefault = @"
EraGenderTable={[59655]=1,[46986414]=2}
EraCharacterTable={[72270339]=true}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(46986414,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(46986414,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(59655,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(39650,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
Era.InstallMaterialEvents()";
        bool xyz2 = false;
        var (board2, _) = RunScenario(luaDefault, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!xyz2)
                {
                    int i = FindSp(p, 59655);
                    Assert.GreaterOrEqual(i, 0, "59655 standard Xyz Summon offered with generic Lv7s");
                    xyz2 = true;
                    return p.SpSummon(i);
                }
                return null;
            }
            return DefaultSelect(p);
        });
        var riders2 = FindMZone(board2.Players[0], 59655);
        Assert.IsNotNull(riders2, "59655 standard Xyz Summoned with generic Lv7s");
        Assert.AreEqual(59655u, riders2.CurrentCode, "59655 keeps printed code (defaults to Diabellstar via eraLinks)");
    }

    [Test]
    public static void Goblin_66676_GoblinAstellar()
    {
        // ① Normal Summon -> search Goblin; ② send Spellcaster from Deck to GY, become Level 2 + levelTwo event
        string lua = GenderHeader + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(66676,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(39650,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(72270339,0,0,LOCATION_DECK,0,POS_FACEDOWN) -- Spellcaster
Debug.AddCard(39650,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool ns = false, lv2 = false;
        var (board, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!ns) { ns = true; return p.Summon(0); }
                if (!lv2) { int i = FindAct(p, 66676); Assert.GreaterOrEqual(i, 0, "66676 ② level-2 offered"); lv2 = true; return p.Activate(i); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int i = FindAct(p, 66676);
                return i >= 0 ? p.Chain(i) : p.Pass();
            }
            if (p.Kind == OcgPromptKind.EffectYesNo)
                return p.Card.Code == 66676 ? p.Yes() : p.No();
            if (p.Kind == OcgPromptKind.SelectSum)
                return OcgSimpleBot.Choose(p, 0, 0, null);
            return DefaultSelect(p);
        });
        var ast = FindMZone(board.Players[0], 66676);
        Assert.IsNotNull(ast, "66676 on field");
        Assert.AreEqual(2u, ast.Level, "66676 became Level 2");
        Assert.IsNotNull(FindInList(board.Players[0].Hand, 39650), "66676 ① searched 39650");
        Assert.IsNotNull(FindInList(board.Players[0].Grave, 72270339), "66676 ② sent Spellcaster to GY");
        Assert.IsTrue(HasHit(hits, "duel:66676:summon", out _), "summon event fired");
        Assert.IsTrue(HasHit(hits, "duel:66676:levelTwo", out _), "levelTwo event fired");
    }

    [TestCase(24079759)]
    [TestCase(27868563)]
    [TestCase(51473858)]
    [TestCase(55320758)]
    [TestCase(34001672)]
    [TestCase(44241999)]
    [TestCase(46014517)]
    public static void Goblin_79651_BikerDirectHit(int code)
    {
        Init();
        var mods = Path.Combine(UnityEngine.Application.dataPath, "..", "Mods");
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(mods, "OcgScripts", "Cards", "OCG", "GoblinBiker.json")));
        var genders = OcgDuelHost.GenderTable(new[] { (uint)code }, null);
        string lua = $@"EraGenderTable={{[{code}]={genders[code]}}}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(79651,0,0,LOCATION_SZONE,5,POS_FACEUP)
Debug.AddCard({code},0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39650,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool attacked = false;
        var (board, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand && !attacked) return p.BattlePhase();
            if (p.Kind == OcgPromptKind.BattleCommand && !attacked)
            {
                attacked = true;
                return p.Attack(0);
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            if (p.Kind == OcgPromptKind.YesNo) return p.Yes();
            return null;
        });
        int damage = 8000 - board.Players[1].LP;
        Assert.Greater(damage, 0);
        var den = hits.FindAll(h => h.Id == "duel:79651:den");
        Assert.AreEqual(1, den.Count);
        Assert.AreEqual(code, den[0].Doer);
        Assert.AreEqual(damage, den[0].Counters);
        Assert.AreEqual(0, den[0].Seat);
        AssertDenOpponent(mods, den[0]);
    }

    static void AssertDenOpponent(string mods, TriggerHit hit)
    {
        var oldControl = scr_System_CentralControl.current;
        var oldSerializer = scr_System_Serializer.current;
        var oldCampaign = scr_System_CampaignManager.current;
        var host = new UnityEngine.GameObject("Den direct hit");
        host.SetActive(false);
        var actors = new Dictionary<int, Character_Trainable>();
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        try
        {
            scr_System_CentralControl.current = host.AddComponent<scr_System_CentralControl>();
            var campaign = scr_System_CampaignManager.current = host.AddComponent<scr_System_CampaignManager>();
            typeof(scr_System_CampaignManager).GetField("map", fields).SetValue(campaign, new Map_Instance());
            typeof(scr_System_CampaignManager).GetField("Index_referenceID", fields).SetValue(campaign, actors);
            scr_System_Serializer.current = host.AddComponent<scr_System_Serializer>();
            var master = scr_System_Serializer.current.MasterList = new MasterList();
            var messages = new List<string>();
            master.humanoid_Races = JsonConvert.DeserializeObject<Humanoid_Race_Index>(
                @"{'list':[{'ID':'humanRace_human','RaceType':['humanRace'],'bodyPartRoot':'core'}]}");
            master.humanoid_Races.RegisterAllID(messages);
            master.humanoid_RaceTemplates.RegisterAllID(messages);
            var traits = File.ReadAllText(Path.Combine(mods, "..", "Data", "PawnDefs", "Traits_nsfw.json"));
            master.Traits_Groups.traits_BODY_SEX = JsonConvert.DeserializeObject<MasterList>(traits).Traits_Groups.traits_BODY_SEX;
            master.Traits_Groups.RegisterAllID(messages);
            master.Traits_Groups.LateInitialize();
            master.BodyPartBases = JsonConvert.DeserializeObject<Index_BodyPartBase>(@"{
                'BodyPart_Base':[{'id':'core','internalID':['vagina','penis']}],
                'BodyInternal_Base':[{'id':'vagina','tags':['vagina']},{'id':'penis','tags':['penis']}] }");
            master.BodyPartBases.RegisterAllID(new List<string>());
            Character_Trainable Actor(int id, bool male)
            {
                var actor = UnityEngine.ScriptableObject.CreateInstance<Character_Trainable>();
                actors.Add(id, actor);
                typeof(Character_Trainable).GetField("referenceID", fields).SetValue(actor, id);
                actor.Appearance = male ? Humanoid_GenderAppearance.Male : Humanoid_GenderAppearance.Female;
                actor.Template = new CharaTrainableTemplate { Appearance = actor.Appearance };
                typeof(Character_Trainable).GetField("Portrait", fields).SetValue(actor, new PortraitManager());
                actor.isTemporaryActor = male;
                actor.Body = JsonConvert.DeserializeObject<Character_Body>(
                    "{'body':[{'baseID':'core','internals':[{'baseID':'" + (male ? "penis" : "vagina") + "'}]}]}");
                actor.Body.ReEstablishParent(actor);
                return actor;
            }
            var biker = Actor(41, true);
            var female = Actor(42, false);
            var roster = new EraDuelRoster();
            roster.BindDuelist(1, female.RefID);
            var opponent = roster.ResolveDuelist(1 - hit.Seat);
            Assert.AreSame(female, opponent);
            Assert.IsTrue(opponent.Body.HasBodyTag("vagina"));
            var scopes = new Dictionary<string, List<Character_Trainable>> {
                ["duelSource"] = new List<Character_Trainable> { biker },
                ["duelOpponent"] = new List<Character_Trainable> { opponent },
                ["duelTargets"] = new List<Character_Trainable> { opponent }
            };
            var gate = typeof(EraDuelEvents).GetMethod("Eligible", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsTrue((bool)gate.Invoke(null, new object[] { 79651, "den", scopes, roster }));
            var path = Path.Combine(mods, "OcgScriptsEra", "Events", "Sex", "EraDuel_nsfw", "EraGoblin_Events.json");
            var events = JsonConvert.DeserializeObject<MasterList>(File.ReadAllText(path), UtilityEX.SerializerSettings).Events;
            events.OnAfterDeserialize();
            events.RegisterAllID(new List<string>());
            Assert.AreEqual(30, events.GetByTrigger(EventTrigger.OnDuelEffect).Count);
            foreach (var def in events.GetByTrigger(EventTrigger.OnDuelEffect))
            {
                if (def.ID != "EraDuel_79651_den") continue;
                var ev = new EventInstance(biker, def.ID, "", immediateInit: false);
                foreach (var pair in scopes) ev.Targets[pair.Key] = pair.Value;
                ev.AppendStrings["duelCardId"] = new List<string> { "79651" };
                ev.AppendStrings["duelTrigger"] = new List<string> { "den" };
                ev.LoadNext(def, "start");
                Assert.IsTrue(ev.isValid);
                Assert.AreSame(biker, ev.Targets["doer"][0]);
                Assert.AreSame(female, ev.Targets["receiver"][0]);
                return;
            }
            Assert.Fail("Den event missing");
        }
        finally
        {
            scr_System_CentralControl.current = oldControl;
            scr_System_Serializer.current = oldSerializer;
            scr_System_CampaignManager.current = oldCampaign;
            foreach (var actor in actors.Values) UnityEngine.Object.DestroyImmediate(actor);
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    [Test]
    public static void Goblin_79651_GoblinsDen()
    {
        // Activate Field Spell -> ① recover Goblin from GY -> ② Male Goblin attacks directly past opp monster + den event
        string lua = GenderHeader + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(79651,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(39650,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39651,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(39652,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(14558127,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39650,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        int denActs = 0;
        bool bp = false, attacked = false;
        var (board, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int i = FindAct(p, 79651);
                if (i >= 0 && denActs < 2) { denActs++; return p.Activate(i); }
                if (!bp) { bp = true; return p.BattlePhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!attacked && p.Attackers.Count > 0) { attacked = true; return p.Attack(0); }
                return null;
            }
            if (p.Kind == OcgPromptKind.YesNo) return p.Yes(); // direct attack yes/no
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return DefaultSelect(p);
        });
        Assert.IsNotNull(FindInList(board.Players[0].Hand, 39651), "79651 ① recovered 39651 from GY");
        Assert.AreEqual(7000, board.Players[1].LP, "79651 ② direct attack dealt 1000 damage");
        Assert.IsTrue(HasHit(hits, "duel:79651:den", out var den) && den.Doer == 39650 && den.Counters == 1000, "79651 den event");
    }

    [Test]
    public static void Goblin_79652_RUMCoronation()
    {
        // Banishes opp female -> Xyz Summons 59652 (even if 59652 previously stored someone else!) + 100050 + crown event
        string lua = GenderHeader + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(79652,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(39650,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
local pr=Debug.AddCard(59652,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(39651,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(14558127,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39650,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Era.SetStoredCharacter(pr,pr,66676,1)
Debug.ReloadFieldEnd()";
        bool activated = false;
        var (board, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!activated) { int i = FindAct(p, 79652); Assert.GreaterOrEqual(i, 0, "79652 offered even with stored char on 59652"); activated = true; return p.Activate(i); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return DefaultSelect(p);
        });
        var pr = FindMZone(board.Players[0], 59652);
        Assert.IsNotNull(pr, "59652 summoned by RUM");
        Assert.AreEqual(14558127u, pr.CurrentCode, "59652 overwrote stored char with 14558127");
        Assert.AreEqual(1, pr.Overlay.Count, "59652 received 1 Xyz Material Token");
        Assert.IsTrue(HasHit(hits, "duel:79652:crown", out var cr) && cr.Doer == 39650 && cr.FirstTarget == 14558127, "crown event");
    }

    [Test]
    public static void Goblin_79653_SinfulSpoilsReins()
    {
        // ① Send Goblin from Deck & equip to female Xyz + rope event; ② detach 1 to protect Goblin from Dark Hole; ③ GY detach 1 to return to hand
        string lua = GenderHeader + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(79653,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(79653,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(53129443,0,0,LOCATION_HAND,0,POS_FACEDOWN) -- Dark Hole
local pr=Debug.AddCard(59652,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39650,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39651,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39650,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
local e=Effect.GlobalEffect()
e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
e:SetCode(EVENT_ADJUST)
e:SetOperation(function(e,tp) e:Reset() Era.AddXyzMaterial(pr,0,2) end)
Duel.RegisterEffect(e,0)";
        bool equipped = false, holed = false, recovered = false;
        var (board, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!equipped)
                {
                    for (int i = 0; i < p.Activatable.Count; i++)
                        if (p.Activatable[i].Card.Code == 79653 && p.Activatable[i].Card.Location == OcgLocation.Hand)
                        { equipped = true; return p.Activate(i); }
                }
                if (!holed) { int i = FindAct(p, 53129443); holed = true; return p.Activate(i); }
                if (!recovered)
                {
                    for (int i = 0; i < p.Activatable.Count; i++)
                        if (p.Activatable[i].Card.Code == 79653 && p.Activatable[i].Card.Location == OcgLocation.Grave)
                        { recovered = true; return p.Activate(i); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return DefaultSelect(p);
        });
        var pr = FindMZone(board.Players[0], 59652);
        Assert.IsNotNull(pr, "59652 survived Dark Hole via 79653 ② replacement");
        Assert.AreEqual(0, pr.Overlay.Count, "1 detached for ② protection, 1 detached for ③ GY recovery");
        Assert.IsNotNull(FindInList(board.Players[0].Hand, 79653), "79653 ③ returned to hand from GY");
        Assert.IsTrue(HasHit(hits, "duel:79653:rope", out var rp) && rp.FirstTarget == 59652, "rope event");
        Assert.IsTrue(HasHit(hits, "duel:79653:shield", out var sh) && sh.FirstTarget == 59652, "shield event");
        Assert.IsTrue(HasHit(hits, "duel:79653:recover", out var rc) && rc.FirstTarget == 59652, "recover event");
    }

    [Test]
    public static void Goblin_39651_HealOpeningFrameBit()
    {
        // Standby Phase heal with 2 females: only the first heal omits skipOpening (Frame==0);
        // heal_master and all subsequent targets pass Frame==1 so L223-224 prints once per activation.
        string lua = GenderHeader + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39651,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(14558127,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(72270339,0,0,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
Debug.AddCard(39650,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39650,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool ended = false;
        bool activated = false;
        var (board, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!ended) { ended = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int i = FindAct(p, 39651);
                if (i >= 0 && !activated) { activated = true; return p.Chain(i); }
                return p.Pass();
            }
            if (p.Kind == OcgPromptKind.EffectYesNo)
            {
                if (p.Card.Code == 39651 && !activated) { activated = true; return p.Yes(); }
                return p.No();
            }
            return DefaultSelect(p);
        });
        Assert.AreEqual(8800, board.Players[0].LP, "39651 ③ gained 400 x 2 LP");
        var heals = hits.FindAll(h => h.Id == "duel:39651:heal" || h.Id == "duel:39651:heal_master");
        Assert.AreEqual(4, heals.Count, "2 females x (heal + heal_master)");
        Assert.AreEqual("duel:39651:heal", heals[0].Id);
        Assert.AreEqual(0, heals[0].Frame, "first heal prints opening");
        Assert.AreEqual("duel:39651:heal_master", heals[1].Id);
        Assert.AreEqual(1, heals[1].Frame, "first heal_master sets skipOpening");
        Assert.AreEqual("duel:39651:heal", heals[2].Id);
        Assert.AreEqual(1, heals[2].Frame, "second heal sets skipOpening");
        Assert.AreEqual("duel:39651:heal_master", heals[3].Id);
        Assert.AreEqual(1, heals[3].Frame, "second heal_master sets skipOpening");
    }

    [Test]
    public static void Goblin_39652_EndPhaseReaction()
    {
        string lua = GenderHeader + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39652,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(14558127,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(39650,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool ended = false;
        var (_, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!ended) { ended = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return DefaultSelect(p);
        });
        Assert.IsTrue(HasHit(hits, "duel:39652:reaction", out var rx) && rx.FirstTarget == 14558127, "39652 End Phase reaction fired");
    }

    [Test]
    public static void Goblin_59651_RecurringEndPhaseCaptiveReaction()
    {
        // Turn 1 EP equips 72270339 (1 equip hit, no double-fire); Turn 2 EP (no new equip) recurs equip hit for 72270339.
        string lua = GenderHeader + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(59651,0,0,LOCATION_MZONE,5,POS_FACEUP_ATTACK)
Debug.AddCard(72270339,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39650,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39650,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39651,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        int ends = 0;
        var (_, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (ends < 2) { ends++; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int i = FindAct(p, 59651);
                return i >= 0 ? p.Chain(i) : p.Pass();
            }
            return DefaultSelect(p);
        });
        var equips = hits.FindAll(h => h.Id == "duel:59651:equip");
        Assert.AreEqual(2, equips.Count, "1 on capture turn EP + 1 recurring on next EP");
        Assert.IsTrue(equips.TrueForAll(h => h.FirstTarget == 72270339));
    }

    [Test]
    public static void Goblin_59655_Effect1Trimmed()
    {
        // Effect ① triggers on opp female monster effect -> sends opp monster & attaches token, NO attach sex event.
        string lua = GenderHeader + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(59655,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(66676,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(72270339,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(14558127,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39650,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool lv2 = false, chained = false;
        var (board, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!lv2) { int i = FindAct(p, 66676); Assert.GreaterOrEqual(i, 0); lv2 = true; return p.Activate(i); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int i = FindAct(p, 59655);
                if (i >= 0 && !chained) { chained = true; return p.Chain(i); }
                return p.Pass();
            }
            return DefaultSelect(p);
        });
        Assert.IsTrue(chained, "59655 ① chained to female effect");
        var riders = FindMZone(board.Players[0], 59655);
        Assert.AreEqual(1, riders.Overlay.Count, "59655 ① attached 1 Xyz Material Token");
        Assert.IsFalse(HasHit(hits, "duel:59655:attach", out _), "59655 ① has no EROTIC_MOVE in JP ERB");
    }

    [Test]
    public static void Goblin_66676_SynchroMaterialTrigger()
    {
        // 66676 (Lv3) + Lv4 Tuner -> Synchro Summon Lv7 Synchro -> 66676 ③ searches Sinful Spoils & emits duel:66676:synchro.
        string lua = GenderHeader + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(66676,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(73580471,0,0,LOCATION_EXTRA,0,POS_FACEDOWN) -- Black Rose Dragon (Lv7 generic Synchro)
Debug.AddCard(72270339,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(79653,0,0,LOCATION_DECK,0,POS_FACEDOWN) -- Sinful Spoils card
Debug.AddCard(39650,1,1,LOCATION_DECK,0,POS_FACEDOWN)
local t=Debug.AddCard(39650,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
local et=Effect.CreateEffect(t)
et:SetType(EFFECT_TYPE_SINGLE)
et:SetCode(EFFECT_ADD_TYPE)
et:SetValue(TYPE_TUNER)
t:RegisterEffect(et)
Debug.ReloadFieldEnd()";
        bool synched = false;
        var (board, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!synched) { int i = FindSp(p, 73580471); Assert.GreaterOrEqual(i, 0, "Synchro Summon offered"); synched = true; return p.SpSummon(i); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int i = FindAct(p, 66676);
                return i >= 0 ? p.Chain(i) : p.Pass();
            }
            if (p.Kind == OcgPromptKind.EffectYesNo)
                return p.Card.Code == 66676 ? p.Yes() : p.No();
            if (p.Kind == OcgPromptKind.SelectSum)
                return OcgSimpleBot.Choose(p, 0, 0, null);
            return DefaultSelect(p);
        });
        Assert.IsNotNull(FindInList(board.Players[0].Hand, 79653), "66676 ③ searched Sinful Spoils 79653");
        Assert.IsTrue(HasHit(hits, "duel:66676:synchro", out var sy) && sy.FirstTarget == 66676, "66676 ③ synchro event fired");
    }

    [Test]
    public static void Goblin_79653_EndPhaseReaction()
    {
        string lua = GenderHeader + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(79653,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(59652,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39650,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39650,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool equipped = false, ended = false;
        var (_, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!equipped) { int i = FindAct(p, 79653); equipped = true; return p.Activate(i); }
                if (!ended) { ended = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return DefaultSelect(p);
        });
        Assert.IsTrue(HasHit(hits, "duel:79653:reaction", out var rx) && rx.FirstTarget == 59652, "79653 End Phase reaction fired");
    }

    [Test]
    public static void Goblin_59650_StenchDirectComAnd39650RegroupScaling()
    {
        var dir = Path.Combine(UnityEngine.Application.dataPath, "..", "Mods", "OcgScriptsEra", "Events", "Sex", "EraDuel_nsfw");
        var evs = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(dir, "EraGoblin_Events.json")))["Events"]["list"];
        var byId = new Dictionary<string, Newtonsoft.Json.Linq.JToken>();
        foreach (var e in evs) byId[(string)e["ID"]] = e;

        // 59650_stench calls com_sex_eraduel_stench_stun directly (no stub/fallback node).
        var stenchNodes = new Dictionary<string, Newtonsoft.Json.Linq.JToken>();
        foreach (var n in byId["EraDuel_59650_stench"]["events"]) stenchNodes[(string)n["label"]] = n;
        Assert.IsFalse(stenchNodes.ContainsKey("fallback"), "59650_stench has no fallback node");
        var stenchOpt = stenchNodes["resolve"]["options"][0];
        Assert.AreEqual("com_sex_eraduel_stench_stun", (string)stenchOpt["apPreviews"][0]["com"]);
        Assert.AreEqual(2, ((Newtonsoft.Json.Linq.JArray)stenchOpt["apSegmentLines"]).Count);
        Assert.AreEqual(6, (int)stenchOpt["apPreviews"][0]["repeat"]);

        // 39650_regroup scales both doggy and doggy_A via goblinRegroupSegments / goblinRegroupSegmentsRepeat.
        var regNodes = new Dictionary<string, Newtonsoft.Json.Linq.JToken>();
        foreach (var n in byId["EraDuel_39650_regroup"]["events"]) regNodes[(string)n["label"]] = n;
        foreach (var lbl in new[] { "resolve", "resolve_1" })
        {
            var opt = regNodes[lbl]["options"][0];
            Assert.AreEqual("goblinRegroupSegments", (string)opt["apSegmentCountKey"], lbl);
            Assert.AreEqual("goblinRegroupSegmentsRepeat", (string)opt["apPreviews"][0]["repeatKey"], lbl);
            Assert.AreEqual(5, ((Newtonsoft.Json.Linq.JArray)opt["apSegmentLines"]).Count, lbl);
        }
    }

    [Test]
    public static void Goblin_99651_HostageCrisis()
    {
        // ① Opp Battle Phase: SS opp GY female (negated) & skip BP + rescue event; ② End Phase: banish from GY & steal opp hand + takeHand event
        string lua = GenderHeader + @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39650,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39651,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39652,0,0,LOCATION_HAND,0,POS_FACEDOWN) -- will be stolen by P1's 99651
Debug.AddCard(39650,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(99651,1,1,LOCATION_SZONE,0,POS_FACEDOWN)
Debug.AddCard(14558127,0,0,LOCATION_GRAVE,0,POS_FACEUP) -- P0's GY female
Debug.AddCard(39651,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool bp = false, ended = false;
        var (board, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!bp) { bp = true; return p.BattlePhase(); }
                if (!ended) { ended = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand) return p.Main2();
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int i = FindAct(p, 99651);
                return i >= 0 ? p.Chain(i) : p.Pass();
            }
            return DefaultSelect(p);
        });
        Assert.IsNotNull(FindMZone(board.Players[1], 14558127), "99651 ① summoned opp GY female to P1's field");
        Assert.IsNotNull(FindInList(board.Players[1].Removed, 99651), "99651 ② banished itself from GY");
        Assert.IsNotNull(FindInList(board.Players[1].Hand, 39652), "99651 ② stole card from opp hand");
        Assert.IsFalse(HasHit(hits, "duel:99651:rescue", out _), "99651 has no EROTIC_MOVE in JP ERB (rescue trimmed)");
        Assert.IsFalse(HasHit(hits, "duel:99651:takeHand", out _), "99651 has no EROTIC_MOVE in JP ERB (takeHand trimmed)");
    }

    [Test]
    public static void GoblinBiker_InteropWithEraGoblins()
    {
        Init();
        uint[] bikers = { 24079759, 27868563, 51473858, 64257161, 55320758, 90711610, 29111045, 64327901, 90946420, 15094540, 50311058, 34001672, 44241999, 46014517, 71100270 };
        foreach (uint id in bikers)
            Assert.IsTrue(OcgDuelHost.Supports(id), "Goblin Biker supported: " + id);

        // 1) Official 90711610 (Grand Entrance) searches ERA Goblin 39650 from Deck;
        // 2) ERA 39653 (Pickpocket) searches official Goblin Biker 24079759 from Deck;
        // 3) ERA 39650 (Ambush Squad) Special Summons from hand because opp controls female Goblin Biker 64257161 (Mean Merciless).
        string lua = @"
EraGenderTable={[39650]=2,[39653]=2,[24079759]=2,[64257161]=1}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(90711610,0,0,LOCATION_HAND,0,POS_FACEDOWN) -- Goblin Biker Grand Entrance
Debug.AddCard(39653,0,0,LOCATION_HAND,0,POS_FACEDOWN)    -- ERA Goblin Pickpocket
Debug.AddCard(39650,0,0,LOCATION_DECK,0,POS_FACEDOWN)    -- ERA Goblin Ambush (only Goblin monster for Grand Entrance if we pick it)
Debug.AddCard(24079759,0,0,LOCATION_DECK,0,POS_FACEDOWN) -- Goblin Biker Dugg Charger
Debug.AddCard(64257161,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK) -- Female Goblin Biker Mean Merciless
Debug.AddCard(24079759,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        bool entrance = false, pickpocket = false, ambush = false;
        var (board, _) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!entrance) { int i = FindAct(p, 90711610); Assert.GreaterOrEqual(i, 0, "Grand Entrance offered"); entrance = true; return p.Activate(i); }
                if (!pickpocket) { int i = FindAct(p, 39653); Assert.GreaterOrEqual(i, 0, "ERA 39653 offered"); pickpocket = true; return p.Activate(i); }
                if (!ambush) { int i = FindAct(p, 39650); Assert.GreaterOrEqual(i, 0, "ERA 39650 hand Quick SS offered off female Mean Merciless"); ambush = true; return p.Activate(i); }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectCard)
            {
                // For Grand Entrance, pick ERA Goblin 39650; for Pickpocket, pick Goblin Biker 24079759
                int idx = entrance && !pickpocket ? FindCard(p, 39650) : FindCard(p, 24079759);
                return p.Select(new[] { idx >= 0 ? idx : 0 });
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return DefaultSelect(p);
        });
        Assert.IsTrue(entrance && pickpocket && ambush, "all three interop steps executed");
        Assert.IsNotNull(FindMZone(board.Players[0], 39650), "ERA 39650 searched by Grand Entrance and SS'd off Mean Merciless");
        Assert.IsNotNull(FindInList(board.Players[0].Hand, 24079759), "Goblin Biker 24079759 searched by ERA 39653");
    }

    [Test]
    public static void GoblinBiker_PresetDeckPlayout()
    {
        Init();
        string root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        foreach (string module in new[] { "EraGeneric", "EraMachines", "EraASkyStriker" })
            OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(root, "Mods", "OcgScriptsEra", "Cards", "ERAOCG_nsfw", module + ".json")));
        var gb = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(root, "Mods", "OcgScripts", "Presets", "Decks", "OCG", "GoblinBiker.json")));
        var era = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(root, "Mods", "OcgScriptsEra", "Presets", "Decks", "ERAOCG", "EraGoblin.json")));
        void ReadDeck(Newtonsoft.Json.Linq.JObject obj, out uint[] main, out uint[] extra)
        {
            var m = new List<uint>(); var e = new List<uint>();
            foreach (var x in (Newtonsoft.Json.Linq.JArray)obj["main"])
            {
                uint id = (uint)x["id"]; int n = (int)x["copies"];
                Assert.IsTrue(OcgDuelHost.Supports(id), "Unsupported main card: " + id);
                for (int i = 0; i < n; i++) m.Add(id);
            }
            foreach (var x in (Newtonsoft.Json.Linq.JArray)obj["extra"])
            {
                uint id = (uint)x["id"]; int n = (int)x["copies"];
                Assert.IsTrue(OcgDuelHost.Supports(id), "Unsupported extra card: " + id);
                for (int i = 0; i < n; i++) e.Add(id);
            }
            if ((string)obj["ruleset"] == "NoRules") EraCatalogChecks.CheckPresetSize(m.Count, e.Count, "EraGoblin");
            else
            {
                Assert.AreEqual(40, m.Count, "GoblinBiker main");
                Assert.LessOrEqual(e.Count, 15, "extra <= 15");
            }
            main = m.ToArray(); extra = e.ToArray();
        }
        ReadDeck(gb, out var gbMain, out var gbExtra);
        ReadDeck(era, out var eraMain, out var eraExtra);
        var all = new List<uint>(gbMain); all.AddRange(gbExtra); all.AddRange(eraMain); all.AddRange(eraExtra);
        var genders = OcgDuelHost.GenderTable(all, null);
        using (var host = new OcgDuelHost(99, new[] { gbMain, eraMain }, new[] { gbExtra, eraExtra }, 0, true, true, genders: genders))
        {
            host.Level[0] = OcgBotLevel.Simple;
            host.Level[1] = OcgBotLevel.Simple;
            for (int i = 0; i < 200 && !host.Finished; i++) host.Step();
            Assert.IsNull(host.Error, "host error: " + host.Error);
        }
        Assert.IsEmpty(scriptErrors, string.Join("\n", scriptErrors));
    }
}
