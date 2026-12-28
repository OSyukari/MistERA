using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using NUnit.Framework;

// Per-card automated tests for:
// - Official OCG Live☆Twin / Evil★Twin (bidirectional Secret Password search across OCG, Alive, LiveWin, EvilWin)
// - ERAOCG Original Evil★Twin (2080 Trouble Luna, 42075 The Evil★Twins)
// - ERAOCG 14.Alive! (59645, 59646, 59647, 159647 Token, 79695, 79696, 79697, 99696, 99697)
// - ERAOCG 48.Live❤Win❤ (59663, 59664, 59667, 59668, 59669, 79674, 79675, 79676, 79677, 79679, 99674, 99679)
public static class OcgEvilTwinChecks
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
        string data = Path.Combine(Directory.GetParent(UnityEngine.Application.dataPath).FullName, "Data");
        OcgLibrary.InitializeDefault(data);
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(data, "Cards", "OCG", "EvilTwin.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(data, "Cards", "ERAOCG_original", "EraOriginalEvilTwin.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(data, "Cards", "ERAOCG_nsfw", "EraAlive.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(data, "Cards", "ERAOCG_nsfw", "EraLiveWin.json")));
        OcgLibrary.ScriptError -= OnScriptError;
        OcgLibrary.ScriptError += OnScriptError;
        scriptErrors.Clear();
    }

    static void OnScriptError(IntPtr duel, string text) { lock (scriptErrors) scriptErrors.Add(text); }

    static string WrapScenario(string bodyLua, string postReloadLua = null)
    {
        var sb = new System.Text.StringBuilder("EraGenderTable={");
        int[] females = {
            36326160, 73810864, 54257392, 81078880, 82699999, 62098216, 6636319, 9205573, 9205574, 36609518, 36609519, 93672138,
            2080, 42075, 59645, 59646, 59647, 159647, 59663, 59664, 59667, 59668, 59669, 14558127
        };
        foreach (int id in females) sb.Append('[').Append(id).Append("]=1,");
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

    static (OcgBoard board, List<TriggerHit> hits) RunScenario(string bodyLua, Func<OcgPrompt, int, OcgReply?> decide, int maxSteps = 200, uint seed = 0, string postReloadLua = null)
    {
        Init();
        string name = "ocgeviltwinchecks_" + System.Threading.Interlocked.Increment(ref serial) + ".lua";
        OcgLibrary.SetVirtualScript(name, WrapScenario(bodyLua, postReloadLua));
        var hits = new List<TriggerHit>();
        var board = new OcgBoard();
        using (var duel = OcgDuel.Create(seed == 0 ? 5000 + (uint)serial : seed))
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
        Assert.IsEmpty(scriptErrors, "Lua script errors:\n" + string.Join("\n", scriptErrors));
        foreach (var h in hits)
        {
            if (h.Id.StartsWith("duel:0:")) continue;
            EraEventChecks.AssertDuelNotifyMatchesComPolarity(h.Id, h.Doer, h.FirstTarget);
        }
        return (board, hits);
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

    static int FindSum(OcgPrompt p, uint code)
    {
        for (int i = 0; i < p.Summonable.Count; i++) if (p.Summonable[i].Code == code) return i;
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

    static OcgCardInfo FindSZone(OcgPlayerBoard pb, uint code)
    {
        foreach (var c in pb.SZone) if (c != null && c.Code == code) return c;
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
    public static void SecretPassword_SearchesOcgAliveLiveWinAndEvilWin()
    {
        // Verify official Secret Password (c61976639.lua) natively finds OCG Live☆Twin, OCG Evil★Twin,
        // ERA AliVe♡Twin, ERA Live☆Win, and ERA Evil★Win Spell/Traps with zero Lua overrides.
        var foundCodes = new HashSet<uint>();
        RunScenario(@"
Debug.AddCard(61976639,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(8083925,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(98360333,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(79695,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(79675,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(99674,0,0,LOCATION_DECK,0,POS_FACEDOWN)
", (p, n) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int idx = FindAct(p, 61976639);
                if (idx >= 0) return p.Activate(idx);
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectCard)
            {
                foreach (var c in p.Cards) foundCodes.Add(c.Card.Code);
                int pick = FindCard(p, 79675);
                return p.Select(new[] { pick >= 0 ? pick : 0 });
            }
            return DefaultSelect(p);
        });
        CollectionAssert.IsSubsetOf(new uint[] { 8083925, 98360333, 79695, 79675, 99674 }, foundCodes,
            "Secret Password must find OCG, Alive, LiveWin, and EvilWin Spell/Traps");
    }

    [Test]
    public static void OriginalEvilTwin_2080_SetsSecretPasswordAndRevivesLinks()
    {
        var (board, _) = RunScenario(@"
Debug.AddCard(2080,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
local k1=Debug.AddCard(9205573,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
k1:CompleteProcedure()
Debug.AddCard(36326160,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(61976639,0,0,LOCATION_DECK,0,POS_FACEDOWN)
local l1=Debug.AddCard(36609518,0,0,LOCATION_GRAVE,0,POS_FACEUP)
l1:CompleteProcedure()
", (p, n) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int sp = FindSp(p, 2080);
                if (sp >= 0) return p.SpSummon(sp);
                int act = FindAct(p, 2080);
                if (act >= 0) return p.Activate(act);
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int idx = FindAct(p, 2080);
                return idx >= 0 ? p.Chain(idx) : p.Pass();
            }
            return DefaultSelect(p);
        });
        Assert.IsNotNull(FindSZone(board.Players[0], 61976639), "2080 sets Secret Password");
        Assert.IsNotNull(FindMZone(board.Players[0], 9205573), "2080 revives Ki-sikil Link");
        Assert.IsNotNull(FindMZone(board.Players[0], 36609518), "2080 revives Lil-la Link");
    }

    [Test]
    public static void OriginalEvilTwin_42075_RevivesWithDoubledAtk()
    {
        var (board, _) = RunScenario(@"
Debug.AddCard(42075,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(36326160,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(73810864,0,0,LOCATION_GRAVE,0,POS_FACEUP)
", (p, n) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int act = FindAct(p, 42075);
                if (act >= 0) return p.Activate(act);
                return null;
            }
            return DefaultSelect(p);
        });
        var ki = FindMZone(board.Players[0], 36326160);
        var lil = FindMZone(board.Players[0], 73810864);
        Assert.IsNotNull(ki, "42075 revived Ki-sikil");
        Assert.IsNotNull(lil, "42075 revived Lil-la");
        Assert.AreEqual(1000, ki.Attack, "42075 doubled Ki-sikil ATK");
        Assert.AreEqual(1000, lil.Attack, "42075 doubled Lil-la ATK");
    }

    [Test]
    public static void EraAlive_59645_59646_59647_And_159647Token_Flow()
    {
        bool attacked = false;
        var trace = new List<string>();
        var (board, hits) = RunScenario(@"
Debug.AddCard(59645,0,0,LOCATION_SZONE,0,POS_FACEUP)
Debug.AddCard(59646,0,0,LOCATION_SZONE,1,POS_FACEUP)
Debug.AddCard(59647,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(36326160,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(73810864,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(79696,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(79697,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(99696,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(99697,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(79695,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(36326160,0,0,LOCATION_DECK,0,POS_FACEDOWN)
", (p, n) =>
        {
            trace.Add($"{n}:{p.Kind}(act={string.Join("/",p.Activatable.Select(a=>a.Card.Code))},atk={string.Join("/",p.Attackers.Select(a=>a.Card.Code))})");
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int act = FindAct(p, 59647);
                if (act >= 0) return p.Activate(act);
                if (!attacked) return p.BattlePhase();
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!attacked && p.Attackers.Count > 0)
                {
                    attacked = true;
                    return p.Attack(0);
                }
                return p.Main2();
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int idx = FindAct(p, 159647);
                if (idx < 0) idx = FindAct(p, 59647);
                return idx >= 0 ? p.Chain(idx) : p.Pass();
            }
            return DefaultSelect(p);
        });
        Assert.Less(board.Players[1].LP, 8000, "159647 Token attacked directly");
        Assert.IsTrue(hits.Any(h => h.Id == "duel:59647:phantom"), "159647 direct attack fired duel:59647:phantom; trace=" + string.Join("; ", trace));
        Assert.IsNull(FindMZone(board.Players[0], 159647), "159647 destroyed at End of Battle Phase");
        Assert.AreEqual(1, board.Players[0].Grave.Count(c => c.Code == 159647));
        Assert.AreEqual(1, hits.Count(h => h.Id == "duel:59647:destroy_open"));
        Assert.GreaterOrEqual(board.Players[0].Hand.Count, 1, "159647 destroyed trigger recovered Alive/LiveDo S/T from GY");
    }

    [Test]
    public static void EraLiveWin_Channel777_Chips_SecretLobby_EasyWin_And_DoubleUp()
    {
        bool used99674 = false;
        bool searchedEasyWin = false;
        var trace = new List<string>();
        var (board, hits) = RunScenario(@"
Debug.AddCard(79674,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(79675,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(99674,0,0,LOCATION_SZONE,0,POS_FACEDOWN)
Debug.AddCard(59663,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(59664,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(79679,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(36326160,0,0,LOCATION_DECK,0,POS_FACEDOWN)
", (p, n) =>
        {
            trace.Add($"{n}:{p.Kind}(act={string.Join("/",p.Activatable.Select(a=>a.Card.Code))})");
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                for (int i = 0; i < p.Activatable.Count; i++)
                    if (p.Activatable[i].Card.Code == 79674 && p.Activatable[i].Card.Location == OcgLocation.Hand)
                        return p.Activate(i);
                int a75 = FindAct(p, 79675);
                if (a75 >= 0) return p.Activate(a75);
                int sum = FindSum(p, 59663);
                if (sum >= 0) return p.Summon(sum);
                int a99 = FindAct(p, 99674);
                if (a99 >= 0 && !used99674)
                {
                    used99674 = true;
                    return p.Activate(a99);
                }
                if (!searchedEasyWin)
                {
                    for (int i = 0; i < p.Activatable.Count; i++)
                        if (p.Activatable[i].Card.Code == 79674 && p.Activatable[i].Card.Location != OcgLocation.Hand)
                        {
                            searchedEasyWin = true;
                            return p.Activate(i);
                        }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int idx = FindAct(p, 59663);
                return idx >= 0 ? p.Chain(idx) : p.Pass();
            }
            if (p.Kind == OcgPromptKind.SelectCard)
            {
                int i63 = FindCard(p, 59663);
                if (i63 >= 0) return p.Select(new[] { i63 });
                int i64 = FindCard(p, 59664);
                if (i64 >= 0) return p.Select(new[] { i64 });
                return p.Select(new[] { 0 });
            }
            return DefaultSelect(p);
        }, postReloadLua: "local t99=Duel.GetFieldCard(0,LOCATION_SZONE,0)\nt99:SetStatus(STATUS_SET_TURN,false)");
        Assert.IsTrue(board.Players[0].Hand.Any(c => c.Code == 79679), "Channel 777 accumulated 3+ Chips and searched Easy Win; trace=" + string.Join("; ", trace));
        Assert.IsTrue(used99674, "99674 Double Up★Challenge was activated; trace=" + string.Join("; ", trace));
        Assert.IsTrue(hits.Any(h => h.Id == "duel:99674:bonus_heads" || h.Id == "duel:99674:bonus_tails"),
            "99674 Double Up★Challenge fired Stage.Notify (hits=" + string.Join(",", hits.Select(h => h.Id)) + ")");
    }

    [Test]
    public static void EraLiveWin_59669_CheatAndEasyWinBurn()
    {
        var (board, _) = RunScenario(@"
Debug.AddCard(79674,0,0,LOCATION_SZONE,5,POS_FACEUP)
Debug.AddCard(59669,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(59663,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(59664,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(36326160,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(73810864,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(79679,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(14558127,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
", (p, n) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int a79 = FindAct(p, 79679);
                if (a79 >= 0) return p.Activate(a79);
                return null;
            }
            return DefaultSelect(p);
        }, postReloadLua: "local fc=Duel.GetFieldCard(0,LOCATION_FZONE,0)\nfc:AddCounter(COUNTER_CHIP,10)");
        var wins = FindMZone(board.Players[0], 59669);
        Assert.IsNotNull(wins);
        Assert.AreEqual(3200, wins.Attack, "59669 gains +1000 ATK with Ki-sikil & Lil-la in GY");
        Assert.AreEqual(6000, board.Players[1].LP, "79679 Easy Win inflicted 2000 damage");
        Assert.IsNull(FindMZone(board.Players[1], 14558127), "79679 destroyed opp monster");
    }
}
