using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels;
using MistEra.Duels.Ocg;
using NUnit.Framework;

// Per-card automated tests for all 7 ERARgOS cards (2 Original: 59595, 61684; 5 ERA: 59596, 79545, 79546, 99578, 99579).
// Verifies 1st-Xyz-material ordering & Bond Level scaling on 59595, GoldMatch, Medea overlay/search/set,
// H.EroineStage Voltage Counters, BreedingTimeOut, ERA Parthe & ERA Adra Trap Monster chains,
// argostars_fallen same-turn activation, StageNotify AP polarity, catalog/loc/event checks, and preset deck playout.
public static class OcgArgostarsChecks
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

    const string GenderHeader = "EraGenderTable={[59595]=1,[59596]=1,[99578]=1,[99579]=1,[91438674]=1,[65889305]=1,[91284003]=1,[38379052]=1,[21050476]=1,[40706444]=1,[39650]=2}\n";

    static readonly List<string> scriptErrors = new List<string>();
    static int serial;

    static void Init()
    {
        string projectRoot = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        string data = Path.Combine(projectRoot, "Data");
        OcgLibrary.InitializeDefault(data);
        string eraDir = Path.Combine(projectRoot, "Mods", "OcgScriptsEra", "Cards", "ERAOCG_nsfw");
        string origDir = Path.Combine(projectRoot, "Mods", "OcgScriptsEra", "Cards", "ERAOCG_original");
        string ocgDir = Path.Combine(projectRoot, "Mods", "OcgScripts", "Cards", "OCG");
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraDir, "EraArgostars.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(origDir, "EraOriginalArgostars.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraDir, "EraGoblin.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(ocgDir, "dragonmaid.json")));
        OcgLibrary.ScriptError -= OnScriptError;
        OcgLibrary.ScriptError += OnScriptError;
        scriptErrors.Clear();
    }

    static void OnScriptError(IntPtr duel, string text) { lock (scriptErrors) scriptErrors.Add(text); }

    static (OcgBoard board, List<TriggerHit> hits) RunScenario(
        string setupLua,
        Func<OcgPrompt, int, OcgReply?> decide,
        Func<string, int, uint, int> eraSource = null,
        int maxSteps = 120)
    {
        Init();
        string name = "ocgargostarschecks_" + System.Threading.Interlocked.Increment(ref serial) + ".lua";
        OcgLibrary.SetVirtualScript(name, setupLua);
        var hits = new List<TriggerHit>();
        var board = new OcgBoard();
        using (var duel = OcgDuel.Create(8000 + (uint)serial))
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

    static int FindSpSummon(OcgPrompt p, uint code)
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
        if (p.Kind == OcgPromptKind.SelectCard || p.Kind == OcgPromptKind.SelectTribute)
        {
            var idx = new List<int>();
            for (int i = 0; i < Math.Max(1, p.Min); i++) idx.Add(i);
            return p.Select(idx);
        }
        if (p.Kind == OcgPromptKind.SelectUnselect)
        {
            if (p.Finishable) return p.Finish();
            return p.Pick(0);
        }
        if (p.Kind == OcgPromptKind.EffectYesNo || p.Kind == OcgPromptKind.YesNo) return p.Yes();
        if (p.Kind == OcgPromptKind.Option) return p.Choose(0);
        if (p.Kind == OcgPromptKind.SelectChain) return p.Activatable.Count > 0 ? p.Chain(0) : p.Pass();
        return p.Pass();
    }

    [Test]
    public static void VictoryAthlethes_FirstMaterialOrdering_Matters()
    {
        string lua = GenderHeader + @"
Debug.SetAIName('Argostars')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI, 5)
Debug.SetPlayerInfo(0, 8000, 0, 0)
Debug.SetPlayerInfo(1, 8000, 0, 0)
Debug.AddCard(91438674, 0, 0, LOCATION_MZONE, 0, POS_FACEUP_ATTACK)
Debug.AddCard(39650, 0, 0, LOCATION_MZONE, 1, POS_FACEUP_ATTACK)
Debug.AddCard(59595, 0, 0, LOCATION_EXTRA, 0, POS_FACEDOWN)
Debug.ReloadFieldEnd()";

        Func<string, int, uint, int> bondSource = (key, pl, code) =>
            key == "argostars_bond" && code == 91438674 ? 12 : 0;

        // Case A: Pick Argostars (91438674) as 1st Xyz Material -> Awakened (+1200 ATK/DEF = 3700)
        bool summonedA = false;
        int selectStepA = 0;
        var (boardA, _) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!summonedA)
                {
                    int sp = FindSpSummon(p, 59595);
                    if (sp >= 0) { summonedA = true; return p.SpSummon(sp); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectCard)
            {
                selectStepA++;
                if (selectStepA == 1)
                {
                    int idx = FindCard(p, 91438674);
                    Assert.GreaterOrEqual(idx, 0, "1st material prompt should contain Adra");
                    return p.Select(new[] { idx });
                }
                int idx2 = FindCard(p, 39650);
                Assert.GreaterOrEqual(idx2, 0, "2nd material prompt should contain Goblin");
                return p.Select(new[] { idx2 });
            }
            if (p.Kind == OcgPromptKind.SelectUnselect)
            {
                if (p.Finishable) return p.Finish();
                int idx2 = FindCard(p, 39650);
                return p.Pick(idx2 >= 0 ? idx2 : 0);
            }
            return DefaultSelect(p);
        }, eraSource: bondSource);

        var aceA = FindMZone(boardA.Players[0], 59595);
        Assert.IsNotNull(aceA, "59595 should be Xyz Summoned (Case A)");
        Assert.AreEqual(3700, aceA.Attack, "Awakened with bond 12 should gain +1200 ATK");
        Assert.AreEqual(3700, aceA.Defense, "Awakened with bond 12 should gain +1200 DEF");

        // Case B: Pick non-Argostars (39650) as 1st Xyz Material, Argostars (91438674) as 2nd -> NOT Awakened (2500)
        bool summonedB = false;
        int selectStepB = 0;
        var (boardB, _) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!summonedB)
                {
                    int sp = FindSpSummon(p, 59595);
                    if (sp >= 0) { summonedB = true; return p.SpSummon(sp); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectCard)
            {
                selectStepB++;
                if (selectStepB == 1)
                {
                    int idx = FindCard(p, 39650);
                    Assert.GreaterOrEqual(idx, 0, "1st material prompt should contain Goblin");
                    return p.Select(new[] { idx });
                }
                int idx2 = FindCard(p, 91438674);
                Assert.GreaterOrEqual(idx2, 0, "2nd material prompt should contain Adra");
                return p.Select(new[] { idx2 });
            }
            if (p.Kind == OcgPromptKind.SelectUnselect)
            {
                if (p.Finishable) return p.Finish();
                int idx2 = FindCard(p, 91438674);
                return p.Pick(idx2 >= 0 ? idx2 : 0);
            }
            return DefaultSelect(p);
        }, eraSource: bondSource);

        var aceB = FindMZone(boardB.Players[0], 59595);
        Assert.IsNotNull(aceB, "59595 should be Xyz Summoned (Case B)");
        Assert.AreEqual(2500, aceB.Attack, "Non-Argostars 1st material must NOT Awaken 59595");
        Assert.AreEqual(2500, aceB.Defense, "Non-Argostars 1st material must NOT Awaken 59595");
    }

    [Test]
    public static void VictoryAthlethes_Bond20_And_BattlePhasePlace()
    {
        string lua = GenderHeader + @"
Debug.SetAIName('Argostars')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI, 5)
Debug.SetPlayerInfo(0, 8000, 0, 0)
Debug.SetPlayerInfo(1, 8000, 0, 0)
Debug.AddCard(91438674, 0, 0, LOCATION_MZONE, 0, POS_FACEUP_ATTACK)
Debug.AddCard(21050476, 0, 0, LOCATION_MZONE, 1, POS_FACEUP_ATTACK)
Debug.AddCard(59595, 0, 0, LOCATION_EXTRA, 0, POS_FACEDOWN)
Debug.AddCard(65889305, 0, 0, LOCATION_GRAVE, 0, POS_FACEUP)
Debug.AddCard(91284003, 0, 0, LOCATION_REMOVED, 0, POS_FACEUP)
Debug.ReloadFieldEnd()";

        bool summoned = false, enteredBp = false, placed = false;
        var (board, _) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!summoned)
                {
                    int sp = FindSpSummon(p, 59595);
                    if (sp >= 0) { summoned = true; return p.SpSummon(sp); }
                }
                if (!enteredBp && p.CanBattlePhase) { enteredBp = true; return p.BattlePhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand) return null;
            if (p.Kind == OcgPromptKind.EffectYesNo && p.Card.Code == 59595)
            {
                placed = true;
                return p.Yes();
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int act = FindAct(p, 59595);
                if (act >= 0) { placed = true; return p.Chain(act); }
                return p.Pass();
            }
            if (p.Kind == OcgPromptKind.SelectCard && placed && p.Max >= 2 && p.Cards.Count >= 2)
                return p.Select(new[] { 0, 1 });
            return DefaultSelect(p);
        }, eraSource: (key, pl, code) => key == "argostars_bond" ? 20 : 0);

        Assert.IsTrue(placed, "59595 ③ should trigger at start of Battle Phase");
        var ace = FindMZone(board.Players[0], 59595);
        Assert.IsNotNull(ace, "59595 should be on field");
        // Base 2500 + Bond 20 (2000) + Tydeu face-up Warrior buff (500) = 5000
        Assert.AreEqual(5000, ace.Attack, "Bond 20 (+2000) + Tydeu (+500) should make 59595 5000 ATK");
        Assert.IsNotNull(FindSZone(board.Players[0], 65889305), "Tydeu should be placed face-up in S/T Zone");
        Assert.IsNotNull(FindSZone(board.Players[0], 91284003), "Capane should be placed face-up in S/T Zone");
    }

    [Test]
    public static void GoldMatch_PlacesTrapAndBanishes()
    {
        string lua = GenderHeader + @"
Debug.SetAIName('Argostars')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI, 5)
Debug.SetPlayerInfo(0, 8000, 0, 0)
Debug.SetPlayerInfo(1, 8000, 0, 0)
Debug.AddCard(61684, 0, 0, LOCATION_HAND, 0, POS_FACEUP)
Debug.AddCard(91438674, 0, 0, LOCATION_HAND, 0, POS_FACEUP)
Debug.AddCard(65889305, 0, 0, LOCATION_DECK, 0, POS_FACEDOWN)
Debug.ReloadFieldEnd()";

        bool activated = false;
        var (board, _) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!activated)
                {
                    int act = FindAct(p, 61684);
                    if (act >= 0) { activated = true; return p.Activate(act); }
                }
                return null;
            }
            return DefaultSelect(p);
        });

        Assert.IsTrue(activated, "61684 should activate");
        Assert.IsNotNull(FindSZone(board.Players[0], 65889305), "61684 should place Argostars Continuous Trap face-up");
        Assert.IsTrue(board.Players[0].Removed.Any(c => c.Code == 91438674), "61684 should banish 1 card from hand");
    }

    [Test]
    public static void Medea_OverlayTrapMonster_And_SetWithTrainAndFallen()
    {
        string lua = GenderHeader + @"
Debug.SetAIName('Argostars')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI, 5)
Debug.SetPlayerInfo(0, 8000, 0, 0)
Debug.SetPlayerInfo(1, 8000, 0, 0)
Debug.AddCard(99578, 0, 0, LOCATION_SZONE, 0, POS_FACEUP)
Debug.AddCard(99579, 0, 0, LOCATION_DECK, 0, POS_FACEDOWN)
Debug.AddCard(59596, 0, 0, LOCATION_GRAVE, 0, POS_FACEUP)
Debug.AddCard(59596, 0, 0, LOCATION_EXTRA, 0, POS_FACEDOWN)
Debug.ReloadFieldEnd()";

        bool ssParthe = false, medeaSet = false, overlayMedea = false, flippedAdra = false;
        var (board, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!ssParthe)
                {
                    int act = FindAct(p, 99578);
                    if (act >= 0) { ssParthe = true; return p.Activate(act); }
                }
                if (medeaSet && !flippedAdra)
                {
                    int act = FindAct(p, 99579);
                    if (act >= 0) { flippedAdra = true; return p.Activate(act); }
                }
                if (!overlayMedea)
                {
                    int sp = FindSpSummon(p, 59596);
                    if (sp >= 0) { overlayMedea = true; return p.SpSummon(sp); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.EffectYesNo && p.Card.Code == 59596)
            {
                medeaSet = true;
                return p.Yes();
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int act = FindAct(p, 59596);
                if (act >= 0) { medeaSet = true; return p.Chain(act); }
                return p.Pass();
            }
            return DefaultSelect(p);
        }, eraSource: (key, pl, code) => key == "argostars_fallen" ? 1 : 0);

        Assert.IsTrue(ssParthe, "99578 should SS itself from S/T Zone as a Trap Monster");
        Assert.IsTrue(medeaSet, "59596 ② in GY should trigger when 99578 is SS from S/T Zone");
        Assert.IsTrue(HasHit(hits, "duel:59596:train", out _), "59596 ② should fire duel:59596:train");
        Assert.IsTrue(flippedAdra, "Fallen 99579 Set by 59596 ② should be activatable the same turn");
        Assert.IsTrue(overlayMedea, "59596 should overlay onto Trap Monster 99578 in Monster Zone");
        Assert.IsNotNull(FindMZone(board.Players[0], 59596), "59596 should be on field");
    }

    [Test]
    public static void HEroineStage_And_BreedingTimeOut_WorkAndFireTrain()
    {
        string lua = GenderHeader + @"
Debug.SetAIName('Argostars')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI, 5)
Debug.SetPlayerInfo(0, 8000, 0, 0)
Debug.SetPlayerInfo(1, 8000, 0, 0)
Debug.AddCard(79545, 0, 0, LOCATION_HAND, 0, POS_FACEUP)
Debug.AddCard(79546, 0, 0, LOCATION_HAND, 0, POS_FACEUP)
Debug.AddCard(91438674, 0, 0, LOCATION_DECK, 0, POS_FACEDOWN)
Debug.AddCard(65889305, 0, 0, LOCATION_DECK, 0, POS_FACEDOWN)
Debug.AddCard(99578, 0, 0, LOCATION_REMOVED, 0, POS_FACEUP)
Debug.AddCard(21050476, 0, 0, LOCATION_MZONE, 0, POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()";

        bool actStage = false, actStageSearch = false, actTimeout = false, actTimeoutSet = false;
        var (board, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!actStage)
                {
                    int act = FindAct(p, 79545);
                    if (act >= 0) { actStage = true; return p.Activate(act); }
                }
                if (!actTimeout)
                {
                    int act = FindAct(p, 79546);
                    if (act >= 0) { actTimeout = true; return p.Activate(act); }
                }
                if (!actStageSearch)
                {
                    int act = FindAct(p, 79545);
                    if (act >= 0) { actStageSearch = true; return p.Activate(act); }
                }
                if (!actTimeoutSet)
                {
                    int act = FindAct(p, 79546);
                    if (act >= 0) { actTimeoutSet = true; return p.Activate(act); }
                }
                return null;
            }
            return DefaultSelect(p);
        });

        Assert.IsTrue(actStage && actStageSearch, "79545 should activate and resolve ② search");
        Assert.IsTrue(actTimeout && actTimeoutSet, "79546 should activate and resolve ③ Set");
        Assert.IsTrue(HasHit(hits, "duel:79546:train", out _), "79546 ③ should fire duel:79546:train");
        var parthe = FindMZone(board.Players[0], 21050476);
        Assert.IsNotNull(parthe);
        Assert.Greater(parthe.Attack, 1400, "79545 Voltage Counters should buff monster ATK");
        Assert.AreEqual(6000, board.Players[0].LP, "Paid 1000 LP for 79545 ② + 1000 LP for 79546 ③");
    }

    [Test]
    public static void EraParthe_And_EraAdra_TrapMonsterChain()
    {
        string lua = GenderHeader + @"
Debug.SetAIName('Argostars')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI, 5)
Debug.SetPlayerInfo(0, 8000, 0, 0)
Debug.SetPlayerInfo(1, 8000, 0, 0)
Debug.AddCard(79546, 0, 0, LOCATION_SZONE, 0, POS_FACEUP)
Debug.AddCard(99578, 0, 0, LOCATION_SZONE, 1, POS_FACEUP)
Debug.AddCard(99579, 0, 0, LOCATION_SZONE, 2, POS_FACEUP)
Debug.AddCard(65889305, 0, 0, LOCATION_DECK, 0, POS_FACEDOWN)
Debug.AddCard(39650, 1, 1, LOCATION_MZONE, 0, POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()";

        bool ssParthe = false, ssAdra = false, parthePopped = false;
        var seen = new List<string>();
        var (board, _) = RunScenario(lua, (p, _) =>
        {
            seen.Add($"{p.Kind}(act={string.Join(",", p.Activatable.Select(a => a.Card.Code))})");
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!ssParthe)
                {
                    int act = FindAct(p, 99578);
                    if (act >= 0) { ssParthe = true; return p.Activate(act); }
                }
                if (!ssAdra)
                {
                    int act = FindAct(p, 99579);
                    if (act >= 0) { ssAdra = true; return p.Activate(act); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.EffectYesNo && ssAdra && p.Card.Code == 99578)
            {
                parthePopped = true;
                return p.Yes();
            }
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            return DefaultSelect(p);
        });

        Assert.IsTrue(ssParthe, "99578 should SS from S/T Zone; seen: " + string.Join(" | ", seen));
        Assert.IsTrue(ssAdra, "99579 should SS from S/T Zone while controlling Argostars Spell");
        Assert.IsTrue(parthePopped, "99578 ④ should trigger when 99579 is SS from S/T Zone");
        Assert.AreEqual(0, board.Players[1].MZone.Count(c => c != null && c.Code != 0), "Opponent monster should be destroyed by 99578 ④");
        Assert.IsNotNull(FindSZone(board.Players[0], 65889305), "99579 ② should place Tydeu from Deck face-up in S/T Zone");
    }

    [Test]
    public static void PresetDeck_Catalog_Localization_And_Events_AreValid()
    {
        Init();
        var catalog = DuelCatalog.Current;
        var deck = catalog.FromJson(File.ReadAllText(DeckCatalog.FindPreset(DuelCatalog.PresetRoot, "EraArgostars.json")));
        var main = new List<uint>();
        var extra = new List<uint>();
        foreach (var card in deck.data)
        {
            if (card.copies <= 0) continue;
            var target = card.recipe != null ? extra : main;
            for (int i = 0; i < card.copies; i++) target.Add((uint)card.id);
        }
        EraCatalogChecks.CheckPresetSize(main.Count, extra.Count, "EraArgostars");

        var ev = new EraEventChecks();
        ev.EventHasOneValidatedRequestAndBothOutcomePaths();
        ev.DuelEventSexComBodyPartScopesAreValid();
        string root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        var eraLoc = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(root, "Mods", "OcgScriptsEra", "Cards", "ERAOCG_nsfw", "Localization", "duel_cards_nsfw_loc.json")))["Dictionary"]["Entries"];
        var origLoc = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(root, "Mods", "OcgScriptsEra", "Cards", "ERAOCG_original", "Localization", "duel_cards_original_loc.json")))["Dictionary"]["Entries"];
        var eraMembers = deck.data.Where(c => catalog.Module(c.id) == "EraArgostars" && c.type != "Token").ToArray();
        Assert.AreEqual(5, eraMembers.Length, "EraArgostars should have 5 cards");
        foreach (var card in eraMembers)
        {
            Assert.IsFalse(string.IsNullOrWhiteSpace(card.desc), card.name);
            CollectionAssert.Contains(card.tags, "E.R.A");
            CollectionAssert.Contains(card.tags, "Argostars");
            foreach (var lang in new[] { "zh-cn", "en-us" })
            {
                Assert.IsNotEmpty((string)eraLoc[lang]["duel_card_" + card.id], lang + " " + card.id);
                Assert.IsNotEmpty((string)eraLoc[lang]["duel_card_desc_" + card.id], lang + " desc " + card.id);
            }
            string zh = (string)eraLoc["zh-cn"]["duel_card_desc_" + card.id];
            StringAssert.Contains("①：", zh, card.name);
            Assert.IsFalse(System.Text.RegularExpressions.Regex.IsMatch(zh, @"[\u3041-\u3096\u30a1-\u30fa]"), card.name);
        }
        var origMembers = deck.data.Where(c => catalog.Module(c.id) == "EraOriginalArgostars" && c.type != "Token").ToArray();
        Assert.AreEqual(2, origMembers.Length, "EraOriginalArgostars should have 2 cards");
        foreach (var card in origMembers)
        {
            Assert.IsFalse(string.IsNullOrWhiteSpace(card.desc), card.name);
            CollectionAssert.DoesNotContain(card.tags, "E.R.A");
            CollectionAssert.Contains(card.tags, "Argostars");
            foreach (var lang in new[] { "zh-cn", "en-us" })
            {
                Assert.IsNotEmpty((string)origLoc[lang]["duel_card_" + card.id], lang + " " + card.id);
                Assert.IsNotEmpty((string)origLoc[lang]["duel_card_desc_" + card.id], lang + " desc " + card.id);
            }
            string zh = (string)origLoc["zh-cn"]["duel_card_desc_" + card.id];
            StringAssert.Contains("①：", zh, card.name);
            Assert.IsFalse(System.Text.RegularExpressions.Regex.IsMatch(zh, @"[\u3041-\u3096\u30a1-\u30fa]"), card.name);
        }

        var host = new OcgDuelHost(
            seed: 424242,
            mains: new[] { main.ToArray(), main.ToArray() },
            extras: new[] { extra.ToArray(), extra.ToArray() },
            firstSeat: 0,
            bot0: true,
            bot1: true);
        host.Duel.EraSource = (key, pl, code) => key == "argostars_bond" ? 15 : key == "argostars_fallen" ? 1 : 0;
        for (int i = 0; i < 60 && !host.Finished; i++)
            host.Step();
        Assert.IsEmpty(scriptErrors, string.Join("\n", scriptErrors));
        host.Dispose();
    }

    [Test]
    public static void HEroineStage_TenVoltageCounters_SetsTrapAndFiresTrain()
    {
        string lua = GenderHeader + @"
Debug.SetAIName('Argostars')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI, 5)
Debug.SetPlayerInfo(0, 8000, 0, 0)
Debug.SetPlayerInfo(1, 8000, 0, 0)
local stage=Debug.AddCard(79545, 0, 0, LOCATION_SZONE, 5, POS_FACEUP)
Debug.PreAddCounter(stage, COUNTER_VOLTAGE, 9)
Debug.AddCard(79546, 0, 0, LOCATION_HAND, 0, POS_FACEUP)
Debug.AddCard(99578, 0, 0, LOCATION_DECK, 0, POS_FACEDOWN)
Debug.ReloadFieldEnd()";

        bool actTimeout = false, stageTriggered = false;
        var (board, hits) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!actTimeout)
                {
                    int act = FindAct(p, 79546);
                    if (act >= 0) { actTimeout = true; return p.Activate(act); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.EffectYesNo && p.Card.Code == 79545)
            {
                stageTriggered = true;
                return p.Yes();
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                int act = FindAct(p, 79545);
                if (act >= 0) { stageTriggered = true; return p.Chain(act); }
                return p.Pass();
            }
            if (p.Kind == OcgPromptKind.YesNo) return p.No(); // decline 79546 optional banish
            return DefaultSelect(p);
        });

        Assert.IsTrue(actTimeout, "79546 should activate to trigger 10th Voltage Counter on 79545");
        Assert.IsTrue(stageTriggered, "79545 ④ should trigger when reaching 10 Voltage Counters");
        Assert.IsTrue(HasHit(hits, "duel:79545:train", out _), "79545 ④ should fire duel:79545:train");
        Assert.IsNotNull(FindSZone(board.Players[0], 99578), "79545 ④ should Set 99578 in S/T Zone");
    }

    [Test]
    public static void ArgostarsContinuousTraps_PrepareInRoster_AndPassTrainEligibility()
    {
        Init();
        var trapCards = new[]
        {
            new CardsDB.CardInfo { id = 99578, name = "E.R.ARG☆S-Fierce Parthe", type = "Trap Card", race = "Continuous", eraGender = "Female", eraCharacter = "era_duel_1684", eraLinks = new[] { 1684 } },
            new CardsDB.CardInfo { id = 99579, name = "E.R.ARG☆S-Glorious Adra", type = "Trap Card", race = "Continuous", eraGender = "Female", eraCharacter = "era_duel_1680", eraLinks = new[] { 1680 } },
            new CardsDB.CardInfo { id = 65889305, name = "Argostars - Lightning Tydeu", type = "Trap Card", race = "Continuous", eraGender = "Female" },
            new CardsDB.CardInfo { id = 91284003, name = "Argostars - Swift Capane", type = "Trap Card", race = "Continuous", eraGender = "Female" },
            new CardsDB.CardInfo { id = 38379052, name = "Argostars - Slayer Eteo", type = "Trap Card", race = "Continuous", eraGender = "Female" },
            new CardsDB.CardInfo { id = 24224830, name = "Called by the Grave", type = "Spell Card", race = "Quick-Play", eraCharacter = "era_duel_1263" }
        };

        var prevCampaign = scr_System_CampaignManager.current;
        var host = new UnityEngine.GameObject("ArgostarsRosterTestHost");
        var created = new List<Character_Trainable>();
        var byRef = new Dictionary<int, Character_Trainable>();
        try
        {
            const System.Reflection.BindingFlags fields = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var campaign = host.AddComponent<scr_System_CampaignManager>();
            typeof(scr_System_CampaignManager).GetField("Index_referenceID", fields).SetValue(campaign, byRef);
            scr_System_CampaignManager.current = campaign;

            int nextRef = 100;
            Character_Trainable MakeActor(bool temporary)
            {
                int id = nextRef++;
                var actor = UnityEngine.ScriptableObject.CreateInstance<Character_Trainable>();
                typeof(Character_Trainable).GetField("referenceID", fields).SetValue(actor, id);
                actor.isTemporaryActor = temporary;
                byRef[id] = actor;
                created.Add(actor);
                return actor;
            }

            var owner = MakeActor(temporary: false);
            var roster = new EraDuelRoster();
            roster.Configure(trapCards);
            roster.BindDuelist(0, owner.RefID);
            roster.Prepare(trapCards, _ => null, (_, __) => MakeActor(temporary: true));

            Assert.IsNull(roster.Resolve(24224830), "Genderless Spell with eraCharacter only must not be assigned in roster");

            var eligibleMethod = typeof(EraDuelEvents).GetMethod("Eligible", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            Assert.IsNotNull(eligibleMethod, "EraDuelEvents.Eligible should exist");

            foreach (int trapId in new[] { 99578, 99579, 65889305, 91284003, 38379052 })
            {
                var athlete = roster.Resolve(trapId);
                Assert.IsNotNull(athlete, $"Argostars Continuous Trap {trapId} must be assigned in EraDuelRoster");
                var scopes = new Dictionary<string, List<Character_Trainable>>
                {
                    ["duelOwner"] = new List<Character_Trainable> { owner },
                    ["duelTargets"] = new List<Character_Trainable> { athlete }
                };
                foreach (int sourceCard in new[] { 59596, 79545, 79546 })
                {
                    bool ok = (bool)eligibleMethod.Invoke(null, new object[] { sourceCard, "train", scopes, roster });
                    Assert.IsTrue(ok, $"EraDuelEvents.Eligible should accept ({sourceCard}, train) for trap {trapId}");
                }
            }
        }
        finally
        {
            scr_System_CampaignManager.current = prevCampaign;
            UnityEngine.Object.DestroyImmediate(host);
            foreach (var actor in created) UnityEngine.Object.DestroyImmediate(actor);
        }
    }
}
