using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels;
using MistEra.Duels.Ocg;
using NUnit.Framework;

// Per-card automated tests for:
// - Official OCG Centur-Ion (0x1A2) & Emblema (0x1B3) + bidirectional ERA interop
// - ERAOCG 19.Indecenturion (59790-59795, 159793 Token, 79693, 99693)
// - StageNotify polarity checks + preset deck playouts
public static class OcgCenturIonChecks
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
        string ocgCards = Directory.Exists(Path.Combine(projectRoot, "Mods", "OcgScripts", "Cards", "OCG"))
            ? Path.Combine(projectRoot, "Mods", "OcgScripts", "Cards", "OCG")
            : Path.Combine(data, "Cards", "OCG");
        string eraCards = Directory.Exists(Path.Combine(projectRoot, "Mods", "OcgScriptsEra", "Cards", "ERAOCG_nsfw"))
            ? Path.Combine(projectRoot, "Mods", "OcgScriptsEra", "Cards", "ERAOCG_nsfw")
            : Path.Combine(data, "Cards", "ERAOCG_nsfw");
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(ocgCards, "CenturIon.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraCards, "EraIndecenturion.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraCards, "EraBranded.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraCards, "EraDogmarra.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraCards, "EraGeneric.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(projectRoot, "Mods", "OcgScriptsEra", "Cards", "ERAOCG_original", "EraOriginalBranded.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraCards, "EraGoblin.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraCards, "EraSlaveTokens.json")));
        OcgLibrary.ScriptError -= OnScriptError;
        OcgLibrary.ScriptError += OnScriptError;
        scriptErrors.Clear();
    }

    static void OnScriptError(IntPtr duel, string text) { lock (scriptErrors) scriptErrors.Add(text); }

    static string WrapScenario(string bodyLua, string postReloadLua = null)
    {
        var sb = new System.Text.StringBuilder("EraGenderTable={");
        int[] females = {
            15005145, 42493140, 96030710, 81696879, 78888899, 97698279,
            8841431, 15982593, 71858682,
            59791, 59792, 59794, 59795
        };
        int[] males = { 39650, 39651, 39652, 39653 };
        foreach (int id in females) sb.Append('[').Append(id).Append("]=1,");
        foreach (int id in males) sb.Append('[').Append(id).Append("]=2,");
        sb.Append("}\nEraCharacterTable={");
        foreach (int id in OcgLibrary.AllCharacterCardIds()) sb.Append('[').Append(id).Append("]=true,");
        sb.Append("}\nDebug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)\n");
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
        int maxSteps = 200,
        uint seed = 0,
        string postReloadLua = null)
    {
        Init();
        string name = "ocgcenturionchecks_" + System.Threading.Interlocked.Increment(ref serial) + ".lua";
        OcgLibrary.SetVirtualScript(name, WrapScenario(bodyLua, postReloadLua));
        var hits = new List<TriggerHit>();
        var board = new OcgBoard();
        using (var duel = OcgDuel.Create(seed == 0 ? 6000 + (uint)serial : seed))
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

    static int FindCard(OcgPrompt p, uint code)
    {
        for (int i = 0; i < p.Cards.Count; i++)
            if (p.Cards[i].Card.Code == code) return i;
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
        if (p.Kind == OcgPromptKind.SelectSum)
        {
            var idx = new List<int>();
            for (int i = 0; i < p.Cards.Count; i++) idx.Add(i);
            return p.Select(idx);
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
    public static void CenturIon_OcgAndEmblemaInterop()
    {
        // Primera Primus (8841431) Synchro Summoned searches ERA Emblema of Enslavement (79693) via official 0x1B3 setcode,
        // and Wake Up Centur-Ion! (92907248) summons Centur-Ion Token (92907249).
        bool summonedPrimus = false;
        bool usedWakeUp = false;
        string diag = "";
        var (board, _) = RunScenario(@"
Debug.AddCard(15005145,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(42493140,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(8841431,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(79693,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(92907248,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(15005145,0,0,LOCATION_SZONE,0,POS_FACEUP)
", (p, n) =>
        {
            diag += $"[{n}:{p.Kind}:sp={string.Join(",", p.SpSummonable.Select(x => x.Code))}:act={string.Join(",", p.Activatable.Select(x => x.Card.Code))}] ";
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!summonedPrimus)
                {
                    int sp = FindSp(p, 8841431);
                    if (sp >= 0) { summonedPrimus = true; return p.SpSummon(sp); }
                }
                if (!usedWakeUp)
                {
                    int act = FindAct(p, 92907248);
                    if (act >= 0) { usedWakeUp = true; return p.Activate(act); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int i88 = FindAct(p, 8841431);
                if (i88 >= 0) return p.Chain(i88);
                return p.Pass();
            }
            if (p.Kind == OcgPromptKind.SelectCard)
            {
                int i79 = FindCard(p, 79693);
                if (i79 >= 0) return p.Select(new[] { i79 });
            }
            return DefaultSelect(p);
        });
        Assert.IsTrue(summonedPrimus, "Synchro Summoned Centur-Ion Primera Primus; diag=" + diag);
        Assert.IsTrue(board.Players[0].Hand.Any(c => c.Code == 79693), "Primera Primus searched ERA Emblema of Enslavement (0x1B3)");
        Assert.IsTrue(usedWakeUp, "Activated Wake Up Centur-Ion!");
        Assert.IsNotNull(FindMZone(board.Players[0], 92907249), "Wake Up Centur-Ion! summoned Centur-Ion Token");
    }

    [Test]
    public static void Indecenturion_AlmirabbitTargetsTheReplenishedPrimera()
    {
        bool activated = false;
        var (board, hits) = RunScenario(@"
Debug.AddCard(59790,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(59791,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
", (p, n) =>
        {
            if (p.Kind != OcgPromptKind.IdleCommand) return DefaultSelect(p);
            if (activated) return null;
            int action = FindAct(p, 59790);
            Assert.GreaterOrEqual(action, 0);
            activated = true;
            return p.Activate(action);
        });
        AssertIndecenturionNotify(hits, 59790, "revive", 59791);
        Assert.AreEqual(2, FindMZone(board.Players[0], 59791).Overlay.Count);
    }

    [TestCase(0, 0, "POS_FACEUP_ATTACK", 59792)]
    [TestCase(1, 1, "POS_FACEUP_ATTACK", 59792)]
    [TestCase(1, 0, "POS_FACEDOWN_DEFENSE", 59792)]
    [TestCase(1, 0, "POS_FACEUP_DEFENSE", 59791)]
    [TestCase(2, 0, "POS_FACEUP_ATTACK", 59791)]
    public static void Indecenturion_TrudeaEndPhaseSnapshotsOneFriendlyFaceUpPrimeraOrSelf(
        int copies, int side, string position, int target)
    {
        // 59792 ERB L240–247, L380. Only the notification target changes, never Trudea's role as source.
        var (_, hits) = RunScenario($@"
Debug.AddCard(59792,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39652,1,1,LOCATION_DECK,0,POS_FACEDOWN)
for slot=1,{copies} do
    Debug.AddCard(59791,{side},{side},LOCATION_MZONE,slot,{position})
end
", (p, n) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (p.Player == 0) return p.EndPhase();
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return DefaultSelect(p);
        });
        var reactions = hits.Where(h => h.Id == "duel:59792:endPhase").ToList();
        Assert.AreEqual(1, reactions.Count);
        Assert.AreEqual(0, reactions[0].Seat);
        Assert.AreEqual(59792, reactions[0].Doer);
        Assert.AreEqual(1, reactions[0].TargetCount);
        Assert.AreEqual(target, reactions[0].FirstTarget);
    }

    static List<TriggerHit> IndecenturionFirstEndPhase(string field, bool throughBattle = false)
    {
        var (_, hits) = RunScenario(field + @"
Debug.AddCard(39652,1,1,LOCATION_DECK,0,POS_FACEDOWN)
", (p, n) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (p.Player == 0 && throughBattle && p.CanBattlePhase) return p.BattlePhase();
                if (p.Player == 0) return p.EndPhase();
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand) return p.Main2();
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return DefaultSelect(p);
        });
        return hits;
    }

    static void AssertIndecenturionNotify(List<TriggerHit> hits, int source, string trigger, int target)
    {
        string id = $"duel:{source}:{trigger}";
        var matches = hits.Where(h => h.Id == id).ToList();
        Assert.AreEqual(1, matches.Count, id);
        Assert.AreEqual(0, matches[0].Seat, id);
        Assert.AreEqual(source, matches[0].Doer, id);
        Assert.AreEqual(1, matches[0].TargetCount, id);
        Assert.AreEqual(target, matches[0].FirstTarget, id);
    }

    [TestCase(59791, false)]
    [TestCase(59791, true)]
    [TestCase(59794, false)]
    [TestCase(59794, true)]
    public static void Indecenturion_BeastKnightReactsOncePerVisitedPhase(int knight, bool throughBattle)
    {
        // Duel UI ERB L2626/2679/2712. Two opposing males still give one reaction per phase.
        var hits = IndecenturionFirstEndPhase($@"
Debug.AddCard({knight},0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39650,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39650,1,1,LOCATION_MZONE,1,POS_FACEUP_DEFENSE)", throughBattle);
        var relevant = hits.Where(h => h.Id == $"duel:{knight}:reaction").ToList();
        Assert.AreEqual(throughBattle ? 3 : 1, relevant.Count);
        AssertIndecenturionNotify(hits, knight, "endPhase", knight);
        Assert.Less(hits.FindLastIndex(h => h.Id == $"duel:{knight}:reaction"),
            hits.FindIndex(h => h.Id == $"duel:{knight}:endPhase"));
        foreach (var hit in relevant)
        {
            Assert.AreEqual(0, hit.Seat, hit.Id);
            Assert.AreEqual(knight, hit.Doer, hit.Id);
            Assert.AreEqual(1, hit.TargetCount, hit.Id);
            Assert.AreEqual(knight, hit.FirstTarget, hit.Id);
        }
    }

    [TestCase(59791)]
    [TestCase(59794)]
    public static void Indecenturion_BeastKnightIgnoresFriendlyAndHiddenMales(int knight)
    {
        var hits = IndecenturionFirstEndPhase($@"
Debug.AddCard({knight},0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39650,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(39650,1,1,LOCATION_MZONE,0,POS_FACEDOWN_DEFENSE)
Debug.AddCard(15005145,1,1,LOCATION_MZONE,1,POS_FACEUP_ATTACK)", true);
        Assert.IsFalse(hits.Any(h => h.Id == $"duel:{knight}:reaction"));
        Assert.IsFalse(hits.Any(h => h.Id == $"duel:{knight}:endPhase"));
    }

    [TestCase(0, 0, "POS_FACEUP_ATTACK", 59795)]
    [TestCase(1, 1, "POS_FACEUP_ATTACK", 59795)]
    [TestCase(1, 0, "POS_FACEDOWN_DEFENSE", 59795)]
    [TestCase(1, 0, "POS_FACEUP_DEFENSE", 59794)]
    [TestCase(2, 0, "POS_FACEUP_ATTACK", 59794)]
    public static void Indecenturion_ChimereaEndPhaseSnapshotsOneFriendlyFaceUpAtriisadeOrSelf(
        int copies, int side, string position, int target)
    {
        // 59795 ERB L300–309. The partner must belong to Chimerea's side of the field.
        var hits = IndecenturionFirstEndPhase($@"
Debug.AddCard(59795,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
for slot=1,{copies} do
    Debug.AddCard(59794,{side},{side},LOCATION_MZONE,slot,{position})
end");
        AssertIndecenturionNotify(hits, 59795, "endPhase", target);
    }

    [TestCase(0, true)]
    [TestCase(1, false)]
    [TestCase(1, true)]
    [TestCase(3, true)]
    public static void Indecenturion_AtriisadeReplacementReportsOnlyCommittedDetaches(int materials, bool accept)
    {
        // 59794 ERB L233–291. A single notification carries the pre-detach round count.
        var (board, hits) = RunScenario(@"
Debug.AddCard(59794,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
", (p, n) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand) return null;
            if (p.Kind == OcgPromptKind.EffectYesNo || p.Kind == OcgPromptKind.YesNo)
                return accept ? p.Yes() : p.No();
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return DefaultSelect(p);
        }, postReloadLua: $@"local x=Duel.GetFieldCard(0,LOCATION_MZONE,0)
local e=Effect.GlobalEffect()
e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
e:SetCode(EVENT_PHASE_START+PHASE_MAIN1)
e:SetOperation(function(ef,tp)
    ef:Reset()
    Era.AddXyzMaterial(x,0,{materials})
    Duel.Destroy(x,REASON_EFFECT)
end)
Duel.RegisterEffect(e,0)");
        var atrii = FindMZone(board.Players[0], 59794);
        if (!accept || materials == 0)
        {
            Assert.IsNull(atrii);
            Assert.IsFalse(hits.Any(h => h.Id == "duel:59794:replace"));
            return;
        }
        Assert.IsNotNull(atrii);
        Assert.AreEqual(materials - 1, atrii.Overlay.Count);
        AssertIndecenturionNotify(hits, 59794, "replace", 59794);
        Assert.AreEqual(materials, hits.Single(h => h.Id == "duel:59794:replace").Counters);
    }

    [Test]
    public static void Indecenturion_TrudeaAlmirabbitPrimeraLoop()
    {
        // Full combo: Legatia -> Link 59792 Trudea (search 79693) -> Tribute for 59790 Almirabbit ->
        // revive Legatia -> Xyz 59791 Beast Knight Primera -> opp has Male 39650 (ATK 1000) ->
        // 59791 ② destroys 39650, inflicts 1000 burn, refunds 2 Xyz Materials, fires duel:59791:milk!
        bool linkedTrudea = false;
        bool tributedTrudea = false;
        bool xyzPrimera = false;
        bool usedPrimera = false;
        var (board, hits) = RunScenario(@"
Debug.AddCard(15982593,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(59792,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(59790,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(59791,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(79693,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39650,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
", (p, n) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!linkedTrudea)
                {
                    int sp = FindSp(p, 59792);
                    if (sp >= 0) { linkedTrudea = true; return p.SpSummon(sp); }
                }
                if (!tributedTrudea)
                {
                    int act = FindAct(p, 59792);
                    if (act >= 0) { tributedTrudea = true; return p.Activate(act); }
                }
                if (!xyzPrimera)
                {
                    int sp = FindSp(p, 59791);
                    if (sp >= 0) { xyzPrimera = true; return p.SpSummon(sp); }
                }
                if (!usedPrimera)
                {
                    int act = FindAct(p, 59791);
                    if (act >= 0) { usedPrimera = true; return p.Activate(act); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int i92 = FindAct(p, 59792);
                if (i92 >= 0) return p.Chain(i92);
                int i90 = FindAct(p, 59790);
                if (i90 >= 0) return p.Chain(i90);
                return p.Pass();
            }
            if (p.Kind == OcgPromptKind.SelectCard)
            {
                int i39 = FindCard(p, 39650);
                if (i39 >= 0) return p.Select(new[] { i39 });
            }
            return DefaultSelect(p);
        }, postReloadLua: "local leg=Duel.GetFieldCard(0,LOCATION_MZONE,0)\nleg:CompleteProcedure()");
        AssertIndecenturionNotify(hits, 59790, "summon", 15982593);
        Assert.IsTrue(linkedTrudea && tributedTrudea && xyzPrimera && usedPrimera,
            $"Completed Trudea({linkedTrudea}) -> Almirabbit({tributedTrudea}) -> Primera({xyzPrimera}) -> Act({usedPrimera})");
        Assert.IsTrue(board.Players[0].Hand.Any(c => c.Code == 79693), "59792 searched Emblema of Enslavement");
        Assert.IsNull(FindMZone(board.Players[1], 39650), "59791 destroyed opponent's male monster");
        Assert.AreEqual(7000, board.Players[1].LP, "59791 inflicted 1000 damage while aroused");
        var primera = FindMZone(board.Players[0], 59791);
        Assert.IsNotNull(primera);
        Assert.AreEqual(2, primera.Overlay.Count, "59791 refunded 2 Xyz Material Tokens while aroused");
        var milk = hits.FirstOrDefault(h => h.Id == "duel:59791:milk");
        Assert.AreEqual("duel:59791:milk", milk.Id, "59791 fired milk trigger");
        Assert.AreEqual(59791, milk.Doer);
        Assert.AreEqual(39650, milk.FirstTarget);
    }

    [Test]
    public static void Indecenturion_ChimereaWyvernAtriisadeAndToken()
    {
        // Auxila -> Link 59795 Chimerea -> revive Auxila -> Tribute for 59793 Wyvern ->
        // Xyz 59794 Atriisade -> 59793 ① summons 159793 Token to opp field ->
        // 59793 ② from GY arouses Atriisade & adds +2 materials ->
        // Battle Phase start triggers 59794 ② doubling ATK to 6000 and firing duel:59794:frenzy!
        bool linkedChimerea = false;
        bool tributedChimerea = false;
        bool xyzAtrii = false;
        bool usedWyvernGy = false;
        bool enteredBp = false;
        var (board, hits) = RunScenario(@"
Debug.AddCard(71858682,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(59795,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(59793,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(59794,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(59793,0,0,LOCATION_GRAVE,0,POS_FACEUP)
", (p, n) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!linkedChimerea)
                {
                    int sp = FindSp(p, 59795);
                    if (sp >= 0) { linkedChimerea = true; return p.SpSummon(sp); }
                }
                if (!tributedChimerea)
                {
                    int act = FindAct(p, 59795);
                    if (act >= 0) { tributedChimerea = true; return p.Activate(act); }
                }
                if (!xyzAtrii)
                {
                    int sp = FindSp(p, 59794);
                    if (sp >= 0) { xyzAtrii = true; return p.SpSummon(sp); }
                }
                if (!usedWyvernGy)
                {
                    int act = FindAct(p, 59793);
                    if (act >= 0) { usedWyvernGy = true; return p.Activate(act); }
                }
                if (!enteredBp && p.CanBattlePhase)
                {
                    enteredBp = true;
                    return p.BattlePhase();
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                return null;
            }
            return DefaultSelect(p);
        }, postReloadLua: "local auxc=Duel.GetFieldCard(0,LOCATION_MZONE,0)\nauxc:CompleteProcedure()");
        AssertIndecenturionNotify(hits, 59795, "ignite", 59795);
        AssertIndecenturionNotify(hits, 59795, "summon", 71858682);
        AssertIndecenturionNotify(hits, 59793, "revive", 59794);
        Assert.IsTrue(linkedChimerea && tributedChimerea && xyzAtrii && usedWyvernGy && enteredBp,
            $"Completed Chimerea({linkedChimerea}) -> Wyvern({tributedChimerea}) -> Atriisade({xyzAtrii}) -> WyvGY({usedWyvernGy}) -> BP({enteredBp})");
        Assert.IsNotNull(FindMZone(board.Players[1], 159793), "59793 ① summoned Shadow-Fiend Token to opponent's field");
        var atrii = FindMZone(board.Players[0], 59794);
        Assert.IsNotNull(atrii);
        Assert.AreEqual(4, atrii.Overlay.Count, "59793 ② added 2 Xyz Materials (2 -> 4)");
        Assert.AreEqual(6000, atrii.Attack, "59794 ② doubled ATK from 3000 to 6000 at Battle Phase start");
        var frenzy = hits.FirstOrDefault(h => h.Id == "duel:59794:frenzy");
        Assert.AreEqual("duel:59794:frenzy", frenzy.Id, "59794 fired frenzy trigger");
        Assert.AreEqual(59794, frenzy.Doer);
    }

    [Test]
    public static void Indecenturion_EmblemaEnslavementAndTemptation()
    {
        // 79693 ① arouses opponent's female 15005145, draws 2, fires duel:79693:brand with distinct doer 59792.
        // 79693 ② from GY banishes face-up female 42493140 in S/T Zone and recovers 79693 to hand.
        // 99693 ② banishes itself from GY, returns 59791 Xyz to Extra Deck, and SS banished 59790 Almirabbit.
        bool usedBrand = false;
        bool usedBrandGy = false;
        bool usedTemptGy = false;
        var (board, hits) = RunScenario(@"
Debug.AddCard(59792,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(79693,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(42493140,0,0,LOCATION_SZONE,0,POS_FACEUP)
Debug.AddCard(99693,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(59791,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(59790,0,0,LOCATION_REMOVED,0,POS_FACEUP)
Debug.AddCard(15005145,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(42493140,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(15005145,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
", (p, n) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!usedBrand)
                {
                    int act = FindAct(p, 79693);
                    if (act >= 0) { usedBrand = true; return p.Activate(act); }
                }
                if (!usedBrandGy)
                {
                    int act = FindAct(p, 79693);
                    if (act >= 0) { usedBrandGy = true; return p.Activate(act); }
                }
                if (!usedTemptGy)
                {
                    int act = FindAct(p, 99693);
                    if (act >= 0) { usedTemptGy = true; return p.Activate(act); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectCard)
            {
                int i15 = FindCard(p, 15005145);
                if (i15 >= 0) return p.Select(new[] { i15 });
            }
            return DefaultSelect(p);
        }, postReloadLua: "local c=Duel.GetFieldCard(0,LOCATION_REMOVED,0)\nc:CompleteProcedure()");
        Assert.IsTrue(usedBrand && usedBrandGy && usedTemptGy, "Activated 79693 ①, 79693 ②, and 99693 ②");
        Assert.AreEqual(3, board.Players[0].Hand.Count, "Drew 2 from 79693 ① + recovered 79693 to hand");
        Assert.IsTrue(board.Players[0].Hand.Any(c => c.Code == 79693), "79693 returned to hand");
        Assert.IsTrue(board.Players[0].Removed.Any(c => c.Code == 42493140), "42493140 banished from S/T Zone");
        Assert.IsNotNull(FindMZone(board.Players[0], 59790), "99693 ② Special Summoned banished 59790 Almirabbit");
        Assert.IsTrue(board.Players[0].Extra.Any(c => c.Code == 59791), "99693 ② returned 59791 Xyz to Extra Deck");
        var brand = hits.FirstOrDefault(h => h.Id == "duel:79693:brand");
        Assert.AreEqual("duel:79693:brand", brand.Id);
        Assert.AreEqual(79693, brand.Doer, "The Spell identifies the trigger source. The brand acts on its target alone.");
        Assert.AreEqual(15005145, brand.FirstTarget);
    }

    [Test]
    public static void Indecenturion_99693_NegateMaleAndGainLp()
    {
        // Face-up 99693 + face-up Indecenturion (59791 with 2 materials).
        // Opponent activates Male 39653 (ATK 1000) -> 99693 ① detaches 1, negates & destroys 39653, gains 1000 LP, fires duel:99693:tempt.
        bool oppActivated = false;
        bool chained99693 = false;
        var (board, hits) = RunScenario(@"
Debug.AddCard(59791,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(99693,0,0,LOCATION_SZONE,0,POS_FACEUP)
Debug.AddCard(39650,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39651,1,1,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(39653,1,1,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(39652,1,1,LOCATION_DECK,0,POS_FACEDOWN)
", (p, n) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (p.Player == 0) return p.EndPhase();
                if (!oppActivated)
                {
                    int act = FindAct(p, 39653);
                    if (act >= 0) { oppActivated = true; return p.Activate(act); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int i99 = FindAct(p, 99693);
                if (i99 >= 0) { chained99693 = true; return p.Chain(i99); }
                return p.Pass();
            }
            return DefaultSelect(p);
        }, postReloadLua: @"local x=Duel.GetFieldCard(0,LOCATION_MZONE,0)
local e=Effect.GlobalEffect()
e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
e:SetCode(EVENT_PHASE_START+PHASE_MAIN1)
e:SetOperation(function(ef,tp) ef:Reset() Era.AddXyzMaterial(x,0,2) end)
Duel.RegisterEffect(e,0)");
        Assert.IsTrue(oppActivated, "Opponent activated male monster effect (39653)");
        Assert.IsTrue(chained99693, "Chained 99693 ①");
        Assert.AreEqual(9000, board.Players[0].LP, "99693 ① gained 1000 LP equal to destroyed male's original ATK");
        var primera = FindMZone(board.Players[0], 59791);
        Assert.IsNotNull(primera);
        Assert.AreEqual(1, primera.Overlay.Count, "99693 ① detached 1 Xyz Material");
        Assert.IsFalse(hits.Any(h => h.Id == "duel:99693:tempt"), "99693 has no source action");
    }

    [Test]
    public static void PresetDeckPlayouts_CenturIonAndEraIndecenturion()
    {
        Init();
        foreach (string deckName in new[] { "CenturIon", "EraIndecenturion" })
        {
            string path = DeckCatalog.FindPreset(DuelCatalog.PresetRoot, deckName + ".json");
            Assert.IsTrue(File.Exists(path), "Preset exists: " + deckName);
            string presetJson = File.ReadAllText(path);
            var db = DuelCatalog.Current.FromJson(presetJson);
            var main = db.data.Where(c => c.recipe == null && c.copies > 0).SelectMany(c => Enumerable.Repeat(c.id, c.copies)).ToArray();
            var extra = db.data.Where(c => c.recipe != null && c.copies > 0).SelectMany(c => Enumerable.Repeat(c.id, c.copies)).ToArray();
            if (new DuelDecks.Draft(db, presetJson).Ruleset == DuelDecks.Ruleset.NoRules)
                EraCatalogChecks.CheckPresetSize(main.Length, extra.Length, deckName);
            else
            {
                Assert.AreEqual(40, main.Length, deckName + " main");
                Assert.LessOrEqual(extra.Length, 15, deckName + " extra");
            }

            var sb = new System.Text.StringBuilder();
            for (int p = 0; p < 2; p++)
            {
                foreach (int id in main) sb.Append("Debug.AddCard(").Append(id).Append(',').Append(p).Append(',').Append(p).Append(",LOCATION_DECK,0,POS_FACEDOWN)\n");
                foreach (int id in extra) sb.Append("Debug.AddCard(").Append(id).Append(',').Append(p).Append(',').Append(p).Append(",LOCATION_EXTRA,0,POS_FACEDOWN)\n");
            }
            RunScenario(sb.ToString(), (pr, idx) =>
            {
                if (pr.Kind == OcgPromptKind.IdleCommand)
                {
                    if (pr.Activatable.Count > 0 && idx < 15) return pr.Activate(0);
                    if (pr.Summonable.Count > 0 && idx < 15) return pr.Summon(0);
                    if (pr.SpSummonable.Count > 0 && idx < 15) return pr.SpSummon(0);
                    return pr.EndPhase();
                }
                if (pr.Kind == OcgPromptKind.BattleCommand) return pr.Main2();
                return DefaultSelect(pr);
            }, maxSteps: 60, seed: 7777);
        }
    }
}
