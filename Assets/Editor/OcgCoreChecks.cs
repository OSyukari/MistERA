using System;
using System.Collections.Generic;
using System.IO;
using MistEra.Duels.Ocg;
using NUnit.Framework;

// ocgcore integration checks (Docs/OCG/Plan_OcgCoreMigration.md, P1). Needs Assets/Plugins/x86_64/ocgcore.dll,
// Data/OcgScripts and Data/OcgCards/cards.json.
public static class OcgCoreChecks
{
    static readonly uint[] BlackwingMain = { 75498415, 75498415, 75498415, 81105204, 81105204, 81105204, 58820853, 58820853, 58820853, 49003716, 49003716, 49003716, 85215458, 85215458, 85215458, 2009101, 2009101, 2009101, 22835145, 22835145, 22835145, 46710683, 46710683, 46710683, 53129443, 5318639, 5318639, 5318639, 91351370, 91351370, 91351370, 44095762, 44095762, 44095762, 59839761, 59839761, 59839761, 70342110, 70342110, 70342110 };
    static readonly uint[] BlackwingExtra = { 33236860, 33236860, 33236860, 9012916, 9012916, 9012916, 69031175, 69031175, 69031175, 76913983, 76913983, 76913983, 17377751, 17377751, 17377751 };
    static readonly uint[] AltergeistMain = { 52927340, 53143898, 53143898, 53143898, 42790071, 42790071, 14558127, 14558127, 89538537, 89538537, 23434538, 23434538, 23434538, 25533642, 25533642, 25533642, 2295440, 18144506, 35261759, 49238328, 49238328, 68462976, 68462976, 10045474, 10045474, 10045474, 10813327, 23924608, 35146019, 35146019, 27541563, 27541563, 53936268, 53936268, 53936268, 61740673, 40605147, 40605147, 41420027, 41420027 };
    static readonly uint[] AltergeistExtra = { 99916754, 86221741, 85289965, 85289965, 49725936, 49725936, 1508649, 1508649, 1508649, 50588353, 41999284, 41999284, 41999284, 94259633, 94259633 };

    const string Puzzle = @"Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(84797028,0,0,LOCATION_SZONE,0,POS_FACEUP)
Debug.AddCard(23434538,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(97268402,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(60764609,0,0,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
Debug.AddCard(87074380,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(73580471,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(28803166,1,1,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
aux.BeginPuzzle()";

    static List<string> scriptErrors = new List<string>();

    static void Init()
    {
        string data = Path.Combine(Directory.GetParent(UnityEngine.Application.dataPath).FullName, "Data");
        OcgLibrary.InitializeDefault(data);
        OcgLibrary.ScriptError -= OnScriptError;
        OcgLibrary.ScriptError += OnScriptError;
        scriptErrors.Clear();
    }

    static void OnScriptError(IntPtr duel, string text) { lock (scriptErrors) scriptErrors.Add(text); }

    [Test]
    public static void OcgCoreLoads()
    {
        Init();
        Assert.IsFalse(string.IsNullOrEmpty(OcgNative.BuildId), "build id");
        Assert.AreNotEqual("unversioned", OcgNative.BuildId);
        Assert.Greater(OcgLibrary.CardCount, 10000, "cards.json");
        Assert.IsTrue(File.Exists(Path.Combine(OcgLibrary.ScriptDirectory, "utility.lua")), "Data/OcgScripts/utility.lua");
    }

    static void InitEraGoblin()
    {
        Init();
        string data = Path.Combine(Directory.GetParent(UnityEngine.Application.dataPath).FullName, "Data");
        string eraDir = Path.Combine(data, "Cards", "ERAOCG_nsfw");
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraDir, "EraGoblin.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraDir, "EraSlaveTokens.json")));
    }

    [Test]
    public static void OcgCoreXyzMaterialTokenLifecycle()
    {
        InitEraGoblin();
        const string script = @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local x1=Debug.AddCard(59652,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
local x2=Debug.AddCard(59655,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
local e=Effect.GlobalEffect()
e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
e:SetCode(EVENT_ADJUST)
e:SetOperation(function(e,tp)
    e:Reset()
    Era.AddXyzMaterial(x1,0,1)
    assert(x1:GetOverlayCount()==1,'attach count')
    local tok=x1:GetOverlayGroup():GetFirst()
    assert(tok:IsCode(100050),'token code')
    assert(tok:IsType(TYPE_TOKEN),'is token')
    assert(not tok:IsType(TYPE_MONSTER+TYPE_SPELL+TYPE_TRAP),'pure overlay token')
    assert(tok:IsCanOverlay(),'transferable from overlay')
    Duel.Overlay(x2,tok)
    assert(x1:GetOverlayCount()==0 and x2:GetOverlayCount()==1,'transfer')
    x2:RemoveOverlayCard(0,1,1,REASON_EFFECT)
    assert(x2:GetOverlayCount()==0,'detach cleared overlay')
    assert(Duel.GetFieldGroupCount(0,LOCATION_GRAVE,0)==0,'detached token vanished')
    Era.AddXyzMaterial(x2,0,1)
    assert(x2:GetOverlayCount()==1,'re-attach')
    Duel.SendtoGrave(x2,REASON_EFFECT)
    assert(Duel.GetFieldGroupCount(0,LOCATION_GRAVE,0)==1,'only xyz in GY, token vanished')
    Stage.Notify('xyz_token_ok',0)
end)
Duel.RegisterEffect(e,0)
aux.BeginPuzzle()";
        OcgLibrary.SetVirtualScript("ocgcorechecks_xyztok.lua", script);
        bool ok = false;
        using (var duel = OcgDuel.Create(777))
        {
            Assert.IsTrue(duel.LoadScript("./script/era.lua"));
            Assert.IsTrue(duel.LoadScript("ocgcorechecks_xyztok.lua"));
            duel.Start();
            var vals = new List<int>();
            var prompt = new OcgPrompt();
            for (int step = 0; step < 32 && !ok; step++)
            {
                duel.Process();
                var b = duel.Buffer;
                for (int o = 0; o < duel.Length;)
                {
                    int len = OcgMsg.Length(b, o);
                    if (len <= 0) break;
                    if (b[o] == OcgMsg.StageNotify && OcgStage.ReadNotify(b, o, out _, vals) == "xyz_token_ok") ok = true;
                    else if (OcgPrompt.IsPrompt(b[o])) { prompt.Parse(b, o); duel.Respond(prompt.Select(new[] { 0 })); }
                    o += len;
                }
                if (duel.Ended) break;
            }
        }
        Assert.IsEmpty(scriptErrors, string.Join("\n", scriptErrors));
        Assert.IsTrue(ok, "Xyz Material Token lifecycle verified");
    }

    [Test]
    public static void OcgCorePersistentSlaveToken()
    {
        InitEraGoblin();
        const string script = @"
EraGenderTable={[66676]=1}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local fem=Debug.AddCard(66676,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
local e=Effect.GlobalEffect()
e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
e:SetCode(EVENT_ADJUST)
e:SetOperation(function(e,tp)
    e:Reset()
    local slave=Era.TransformToSlave(0,fem,e)
    assert(slave~=nil,'slave summoned')
    assert(slave:IsOriginalCodeRule(100051),'spellcaster slave 100051')
    assert(slave:GetCode()==66676,'slave displays stored character name')
    assert(slave:IsType(TYPE_MONSTER) and slave:IsType(TYPE_NORMAL),'normal monster')
    assert(not slave:IsType(TYPE_TOKEN),'not expendable TYPE_TOKEN')
    assert(Era.OriginCode(slave)==66676,'origin preserved on field')
    Duel.SendtoGrave(slave,REASON_EFFECT)
    assert(slave:IsLocation(LOCATION_GRAVE),'persisted in GY')
    assert(Era.OriginCode(slave)==66676,'origin preserved in GY')
    Stage.Notify('slave_ok',0)
end)
Duel.RegisterEffect(e,0)
aux.BeginPuzzle()";
        OcgLibrary.SetVirtualScript("ocgcorechecks_slave.lua", script);
        bool ok = false;
        using (var duel = OcgDuel.Create(778))
        {
            Assert.IsTrue(duel.LoadScript("./script/era.lua"));
            Assert.IsTrue(duel.LoadScript("ocgcorechecks_slave.lua"));
            duel.Start();
            var vals = new List<int>();
            for (int step = 0; step < 32 && !ok; step++)
            {
                duel.Process();
                var b = duel.Buffer;
                for (int o = 0; o < duel.Length;)
                {
                    int len = OcgMsg.Length(b, o);
                    if (len <= 0) break;
                    if (b[o] == OcgMsg.StageNotify && OcgStage.ReadNotify(b, o, out _, vals) == "slave_ok") ok = true;
                    o += len;
                }
                if (duel.Waiting || duel.Ended) break;
            }
        }
        Assert.IsEmpty(scriptErrors, string.Join("\n", scriptErrors));
        Assert.IsTrue(ok, "Persistent slave Normal Monster verified");
    }

    [Test]
    public static void OcgCoreGoblinScriptsLoadAndRun()
    {
        InitEraGoblin();
        uint[] goblins = { 39650, 39651, 39652, 39653, 59650, 59651, 59652, 59655, 66676, 79651, 79652, 79653, 99651 };
        foreach (uint code in goblins)
            Assert.IsTrue(OcgDuelHost.Supports(code), "Goblin card supported: " + code);

        const string script = @"
EraGenderTable={[39650]=2,[39651]=2,[39652]=2,[39653]=2,[59650]=2,[59651]=2,[59652]=1,[59655]=1,[66676]=1}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39650,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(39650,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39651,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39652,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39653,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(79651,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(79652,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(79653,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(99651,0,0,LOCATION_SZONE,0,POS_FACEDOWN)
Debug.AddCard(59650,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(59651,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(59652,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(59655,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(66676,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(66676,1,1,LOCATION_GRAVE,0,POS_FACEUP)
Debug.ReloadFieldEnd()
aux.BeginPuzzle()";
        OcgLibrary.SetVirtualScript("ocgcorechecks_goblin.lua", script);
        using (var duel = OcgDuel.Create(779))
        {
            Assert.IsTrue(duel.LoadScript("./script/era.lua"));
            Assert.IsTrue(duel.LoadScript("ocgcorechecks_goblin.lua"));
            duel.Start();
            var player = new RandomPlayer(duel, 0);
            player.RunUntilPrompt();
            Assert.AreEqual(OcgPromptKind.IdleCommand, player.Prompt.Kind, "reaches Main Phase");
            bool ambush = false, pickpocket = false, princess = false, den = false, rum = false;
            foreach (var a in player.Prompt.Activatable)
            {
                if (a.Card.Code == 39650) ambush = true;
                if (a.Card.Code == 39653) pickpocket = true;
                if (a.Card.Code == 59652) princess = true;
                if (a.Card.Code == 79651) den = true;
                if (a.Card.Code == 79652) rum = true;
            }
            Assert.IsTrue(ambush, "39650 Ambush Squad hand Quick SS offered");
            Assert.IsTrue(pickpocket, "39653 Pickpocket Squad hand search offered");
            Assert.IsTrue(princess, "59652 Princess Goblin alt summon offered");
            Assert.IsTrue(den, "79651 Goblin's Den activation offered");
            Assert.IsTrue(rum, "79652 RUM Coronation activation offered");
        }
        Assert.IsEmpty(scriptErrors, string.Join("\n", scriptErrors));
    }

    [Test]
    public static void OcgCoreGoblinTriggerPayloads()
    {
        InitEraGoblin();
        // Verify 59652 (Princess Goblin, having copied female 66676) fires "duel:59652:boost" at End Phase
        // with a Male Goblin (39650) as doer (sourceCode) and 66676 as receiver (targetCode), not 66676 -> 66676.
        const string script = @"
EraGenderTable={[39650]=2,[59652]=1,[66676]=1}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local gob=Debug.AddCard(39650,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
local pr=Debug.AddCard(59652,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
local pr2=Debug.AddCard(59652,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(39651,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39651,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Era.SetStoredCharacter(pr,pr,66676,1)
Era.SetStoredCharacter(pr2,pr2,66676,1)
Era.SetStoredCharacter(pr2,pr2,59655,1)
assert(pr2:GetCode()==59655 and Era.OriginCode(pr2)==59655,'stored character persists in GY and overwrites cleanly')
Debug.ReloadFieldEnd()";
        OcgLibrary.SetVirtualScript("ocgcorechecks_goblin_triggers.lua", script);
        bool sawBoost = false;
        int boostDoer = 0, boostTarget = 0;
        using (var duel = OcgDuel.Create(780))
        {
            Assert.IsTrue(duel.LoadScript("./script/era.lua"));
            Assert.IsTrue(duel.LoadScript("ocgcorechecks_goblin_triggers.lua"));
            duel.Start();
            var vals = new List<int>();
            var prompt = new OcgPrompt();
            for (int step = 0; step < 32 && !sawBoost; step++)
            {
                duel.Process();
                var b = duel.Buffer;
                for (int o = 0; o < duel.Length;)
                {
                    int len = OcgMsg.Length(b, o);
                    if (len <= 0) break;
                    if (b[o] == OcgMsg.StageNotify)
                    {
                        string text = OcgStage.ReadNotify(b, o, out _, vals);
                        if (text == "duel:59652:boost")
                        {
                            sawBoost = true;
                            boostDoer = vals.Count > 0 ? vals[0] : 0;
                            boostTarget = vals.Count > 4 ? vals[4] : 0;
                        }
                    }
                    else if (OcgPrompt.IsPrompt(b[o]))
                    {
                        prompt.Parse(b, o);
                        if (prompt.Kind == OcgPromptKind.IdleCommand) duel.Respond(prompt.EndPhase());
                        else if (prompt.Kind == OcgPromptKind.SelectChain && prompt.Activatable.Count > 0) duel.Respond(prompt.Chain(0));
                        else duel.Respond(prompt.Pass());
                    }
                    o += len;
                }
                if (duel.Ended) break;
            }
        }
        Assert.IsEmpty(scriptErrors, string.Join("\n", scriptErrors));
        Assert.IsTrue(sawBoost, "59652 End Phase boost trigger fired");
        Assert.AreEqual(39650, boostDoer, "doer must be Male Goblin 39650, not Princess Goblin's copied female");
        Assert.AreEqual(66676, boostTarget, "receiver must be Princess Goblin's copied female 66676");
    }

    [Test]
    public static void OcgCoreDebugManipulation()
    {
        Init();
        // 60764609 = Fiendsmith Engraver (HOPT discard to search Fiendsmith S/T)
        // 98567237 = Fiendsmith's Tract
        // 89631139 = Blue-Eyes White Dragon
        uint[] p0Main =
        {
            60764609, 60764609, 60764609, 98567237, 98567237,
            89631139, 89631139, 89631139, 89631139, 89631139,
            89631139, 89631139, 89631139, 89631139, 89631139
        };
        uint[] p1Main =
        {
            89631139, 89631139, 89631139, 89631139, 89631139,
            89631139, 89631139, 89631139, 89631139, 89631139
        };
        using (var host = new OcgDuelHost(4242, new[] { p0Main, p1Main }, new[] { Array.Empty<uint>(), Array.Empty<uint>() },
            firstSeat: 0, bot0: false, bot1: true))
        {
            host.Step();
            Assert.IsTrue(host.AwaitingHuman && host.Prompt.Kind == OcgPromptKind.IdleCommand, "starts at P1 IdleCommand");

            // 1. Special Summon opponent's monster from opponent's Deck directly onto opponent's MZone 2
            var opp = host.Board.Players[host.SeatToCore(1)];
            int oppDeckBefore = opp.Deck.Count;
            Assert.IsTrue(host.DebugMoveCard(1, OcgLocation.Deck, 0, 1, OcgLocation.MZone, 2, OcgPosition.FaceUpAttack, specialSummon: true),
                "debug special summon to opponent MZone 2");
            Assert.AreEqual(oppDeckBefore - 1, host.Board.Players[host.SeatToCore(1)].Deck.Count);
            Assert.IsNotNull(host.Board.Players[host.SeatToCore(1)].MZone[2], "opponent monster summoned");
            Assert.AreEqual(89631139u, host.Board.Players[host.SeatToCore(1)].MZone[2].Code);

            // Change position + add counter on opponent's monster
            Assert.IsTrue(host.DebugSetPosition(1, OcgLocation.MZone, 2, OcgPosition.FaceUpDefense));
            Assert.AreEqual(OcgPosition.FaceUpDefense, host.Board.Players[host.SeatToCore(1)].MZone[2].Position);
            Assert.IsTrue(host.DebugAddCounter(1, OcgLocation.MZone, 2, 2));
            Assert.IsTrue(host.Board.Players[host.SeatToCore(1)].MZone[2].Counters.Count > 0, "counter added");

            // 2. Ensure two copies of Engraver (60764609) are in P1 hand and Tract (98567237) is in P1 deck
            int CountInHand(uint code)
            {
                int n = 0;
                foreach (var c in host.Board.Players[host.SeatToCore(0)].Hand) if (c.Code == code) n++;
                return n;
            }
            while (CountInHand(60764609) < 2)
            {
                var p0 = host.Board.Players[host.SeatToCore(0)];
                int idx = p0.Deck.FindIndex(c => c.Code == 60764609);
                Assert.IsTrue(idx >= 0, "engraver in deck");
                Assert.IsTrue(host.DebugMoveCard(0, OcgLocation.Deck, idx, 0, OcgLocation.Hand, 0, OcgPosition.FaceUp), "search engraver");
            }
            // Ensure at least 2 Tracts in deck so both HOPT activations have a target
            for (int guard = 0; guard < 3; guard++)
            {
                var p0 = host.Board.Players[host.SeatToCore(0)];
                int hi = p0.Hand.FindIndex(c => c.Code == 98567237);
                if (hi < 0) break;
                Assert.IsTrue(host.DebugMoveCard(0, OcgLocation.Hand, hi, 0, OcgLocation.Deck, 0, OcgPosition.FaceDown), "return tract to deck");
            }

            // 3. Activate Fiendsmith Engraver (60764609) HOPT hand effect
            int FindEngraverAct()
            {
                for (int i = 0; i < host.Prompt.Activatable.Count; i++)
                    if (host.Prompt.Activatable[i].Card.Code == 60764609) return i;
                return -1;
            }
            int actIdx = FindEngraverAct();
            Assert.IsTrue(actIdx >= 0, $"Engraver hand effect offered after debug search (prompt={host.Prompt.Kind}, acts={host.Prompt.Activatable.Count}, hand={CountInHand(60764609)}, deckTract={host.Board.Players[host.SeatToCore(0)].Deck.FindAll(c => c.Code == 98567237).Count}, errs={string.Join(";", scriptErrors)})");
            host.Reply(host.Prompt.Activate(actIdx));
            for (int step = 0; step < 16 && host.AwaitingHuman && host.Prompt.Kind != OcgPromptKind.IdleCommand; step++)
                host.Reply(host.SuggestReply());
            Assert.AreEqual(OcgPromptKind.IdleCommand, host.Prompt.Kind, "returned to IdleCommand after Engraver resolved");

            // Second Engraver in hand must now be blocked by HOPT
            Assert.AreEqual(-1, FindEngraverAct(), "HOPT blocks second Engraver activation");

            // 4. Reset HOPT on the remaining Engraver in hand -> must become activatable again immediately!
            int secondEngraver = host.Board.Players[host.SeatToCore(0)].Hand.FindIndex(c => c.Code == 60764609);
            Assert.IsTrue(secondEngraver >= 0, "second Engraver still in hand");
            Assert.IsTrue(host.DebugResetCardUses(0, OcgLocation.Hand, secondEngraver), "reset card HOPT");
            Assert.IsTrue(FindEngraverAct() >= 0, "Engraver re-activatable immediately after HOPT reset");

            // 5. LP + Draw + Mill + Shuffle
            Assert.IsTrue(host.DebugSetLP(0, 4200));
            Assert.AreEqual(4200, host.Board.Players[host.SeatToCore(0)].LP);
            int handBefore = host.Board.Players[host.SeatToCore(0)].Hand.Count;
            Assert.IsTrue(host.DebugDraw(0));
            Assert.AreEqual(handBefore + 1, host.Board.Players[host.SeatToCore(0)].Hand.Count);
            int gyBefore = host.Board.Players[host.SeatToCore(0)].Grave.Count;
            Assert.IsTrue(host.DebugMill(0));
            Assert.AreEqual(gyBefore + 1, host.Board.Players[host.SeatToCore(0)].Grave.Count);
            Assert.IsTrue(host.DebugShuffleDeck(0));

            // 6. Save & Restore round-trip with debug ops
            var save = host.CreateSave();
            Assert.IsNotNull(save.debugOps);
            Assert.IsTrue(save.debugOps.Count > 0);
            using (var restored = OcgDuelHost.Restore(save))
            {
                Assert.IsFalse(restored.RestoreFailed, "Restore succeeded after debug edits: " + restored.Error);
                Assert.AreEqual(4200, restored.Board.Players[restored.SeatToCore(0)].LP);
                Assert.IsNotNull(restored.Board.Players[restored.SeatToCore(1)].MZone[2]);
                Assert.AreEqual(89631139u, restored.Board.Players[restored.SeatToCore(1)].MZone[2].Code);
            }
        }
        Assert.IsEmpty(scriptErrors, string.Join("\n", scriptErrors));
    }

    [Test]
    public static void OcgCorePuzzleReachesMainPhasePrompt()
    {
        Init();
        OcgLibrary.SetVirtualScript("ocgcorechecks_puzzle.lua", Puzzle);
        using (var duel = OcgDuel.Create(12345))
        {
            Assert.IsTrue(duel.LoadScript("ocgcorechecks_puzzle.lua"));
            duel.Start();
            var player = new RandomPlayer(duel, 0);
            player.RunUntilPrompt();
            Assert.AreEqual(OcgPromptKind.IdleCommand, player.Prompt.Kind, "first prompt");
            // Player 0 can Synchro Summon Black Rose Dragon (Effect Veiler + Engraver) from the Extra Deck.
            bool blackRose = false;
            foreach (var c in player.Prompt.SpSummonable) blackRose |= c.Code == 73580471;
            Assert.IsTrue(blackRose, "Black Rose Dragon offered as a Special Summon");
            Assert.IsTrue(player.Prompt.CanBattlePhase || player.Prompt.CanEndPhase);
        }
        Assert.IsEmpty(scriptErrors, string.Join("\n", scriptErrors));
    }

    [Test]
    public static void OcgCoreBoardReads()
    {
        Init();
        OcgLibrary.SetVirtualScript("ocgcorechecks_puzzle.lua", Puzzle);
        var board = new OcgBoard();
        using (var duel = OcgDuel.Create(12345))
        {
            duel.LoadScript("ocgcorechecks_puzzle.lua");
            duel.Start();
            new RandomPlayer(duel, 0).RunUntilPrompt();
            board.Read(duel, true);
            var me = board.Players[0];
            var opp = board.Players[1];
            Assert.AreEqual(8000, me.LP);
            Assert.AreEqual(8000, opp.LP);
            Assert.AreEqual(1, board.Turn, "turn");
            Assert.AreEqual(0, board.TurnPlayer, "turn player");
            Assert.AreEqual(0x04, board.Phase, "Main Phase 1");
            AssertCard(me.MZone[0], 23434538, OcgLocation.MZone, 0, OcgPosition.FaceUpAttack);    // Maxx "C"
            // Clockwork Night: face-up monsters become Machine, your Machines gain 500 ATK — the query reports live values.
            Assert.AreEqual(500, me.MZone[0].BaseAttack, "Maxx \"C\" base ATK");
            Assert.AreEqual(1000, me.MZone[0].Attack, "Maxx \"C\" ATK with Clockwork Night");
            Assert.AreEqual(0x20u, me.MZone[0].Race, "Maxx \"C\" is a Machine under Clockwork Night");
            AssertCard(me.MZone[1], 97268402, OcgLocation.MZone, 1, OcgPosition.FaceUpAttack);    // Effect Veiler
            Assert.AreEqual(1u, me.MZone[1].Level);
            AssertCard(me.MZone[2], 60764609, OcgLocation.MZone, 2, OcgPosition.FaceUpAttack);    // Fiendsmith Engraver
            Assert.IsNull(me.MZone[3]);
            AssertCard(me.SZone[0], 84797028, OcgLocation.SZone, 0, 0x5);    // Clockwork Night, POS_FACEUP as the puzzle set it
            Assert.AreEqual(1, me.Grave.Count);
            Assert.AreEqual(87074380u, me.Grave[0].Code);                                          // Machina Citadel
            Assert.AreEqual(1, me.Extra.Count);
            Assert.AreEqual(73580471u, me.Extra[0].Code);                                          // Black Rose Dragon
            Assert.AreEqual(0, me.Hand.Count);
            AssertCard(opp.MZone[2], 28803166, OcgLocation.MZone, 2, OcgPosition.FaceUpAttack);   // Lacrima
            Assert.AreEqual(1, opp.MZone[2].Controller);
        }

        using (var duel = NewDeckDuel(777))
        {
            var player = new RandomPlayer(duel, 1);
            player.RunUntilPrompt();
            board.Read(duel, true);
            for (int p = 0; p < 2; p++)
            {
                var pb = board.Players[p];
                Assert.AreEqual(40, pb.Deck.Count + pb.Hand.Count, "main deck cards, player " + p);
                Assert.AreEqual(pb.DeckCount, pb.Deck.Count, "deck count, player " + p);
                Assert.AreEqual(15, pb.Extra.Count, "extra deck, player " + p);
            }
            ulong before = board.Fingerprint();
            board.Read(duel, true);
            Assert.AreEqual(before, board.Fingerprint(), "reading twice changes the fingerprint");

            byte[] snap = duel.SaveSnapshot();
            int turn = duel.Turn;
            player.Run(60);
            duel.LoadSnapshot(snap);
            Assert.AreEqual(turn, duel.Turn, "turn restored with the snapshot");
            board.Read(duel, true);
            Assert.AreEqual(before, board.Fingerprint(), "fingerprint after restore");
        }
        Assert.IsEmpty(scriptErrors, string.Join("\n", scriptErrors));
    }

    // Random duels answered only through OcgPrompt's reply builders: every prompt parses, the core accepts most
    // replies (retries come from random picks the core rejects, e.g. announce card), and the common kinds appear.
    [Test]
    public static void OcgCorePromptsParseAndReply()
    {
        Init();
        var seen = new HashSet<OcgPromptKind>();
        int replies = 0, retries = 0;
        for (int i = 0; i < 12; i++)
        {
            using (var duel = NewDeckDuel((uint)(900 + i)))
            {
                var player = new RandomPlayer(duel, 100 + i);
                player.Run(1500);
                foreach (var k in player.KindsSeen) seen.Add(k);
                replies += player.Responses;
                retries += player.Retries;
            }
        }
        foreach (var kind in new[] { OcgPromptKind.IdleCommand, OcgPromptKind.BattleCommand, OcgPromptKind.SelectChain,
                     OcgPromptKind.SelectCard, OcgPromptKind.SelectPlace, OcgPromptKind.SelectPosition, OcgPromptKind.EffectYesNo })
            Assert.IsTrue(seen.Contains(kind), kind + " never prompted");
        Assert.Less(retries, replies / 5, "too many rejected replies: " + retries + " / " + replies);
        Assert.IsEmpty(scriptErrors, string.Join("\n", scriptErrors));
    }

    const string StageScript = @"local e1=Effect.GlobalEffect()
e1:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
e1:SetCode(EVENT_PHASE_START+PHASE_STANDBY)
e1:SetOperation(function(e,tp)
	local p=Duel.GetTurnPlayer()
	Stage.Notify('standby',p,Duel.GetTurnCount())
	if Stage.Ask(p,'bless',2,1,Era.Get('love',p))==0 then
		Duel.Recover(p,Era.Get('love',p),REASON_EFFECT)
	else
		Duel.Damage(p,100,REASON_EFFECT)
	end
end)
Duel.RegisterEffect(e1,0)";

    // Mist Era core extensions: Stage.Notify in the message stream, Stage.Ask as a prompt, Era.Get read from C#.
    // Era values are logged in read order: snapshot restore truncates the log, and a replay fed the log reproduces
    // the duel even when the live values have changed.
    [Test]
    public static void OcgCoreStageEvents()
    {
        Init();
        OcgLibrary.SetVirtualScript("ocgcorechecks_stage.lua", StageScript);
        List<OcgReply> log;
        List<int> eraLog;
        ulong hashA;
        using (var duel = NewDeckDuel(4242))
        {
            duel.EraSource = (key, player, code) => key == "love" ? 62 : 0;
            Assert.IsTrue(duel.LoadScript("ocgcorechecks_stage.lua"));
            var a = new RandomPlayer(duel, 7);
            a.Run(150);
            Assert.IsFalse(a.Done, "duel ended before 150 replies");
            Assert.Greater(a.StageAsks, 0, "Stage.Ask prompts");
            Assert.Greater(a.StageNotifies, 0, "Stage.Notify messages");
            Assert.Greater(a.RecoverHits, 0, "Duel.Recover with the Era.Get value");
            Assert.Greater(duel.EraLog.Count, 0, "Era.Get reads logged");
            // a stopped at its 150th prompt with the 150th reply set but not processed yet
            hashA = a.Hash;
            log = new List<OcgReply>(a.Log);
            eraLog = new List<int>(duel.EraLog);

            int eraAtSnap = duel.EraLog.Count;
            byte[] snap = duel.SaveSnapshot();
            a.Run(150);
            duel.LoadSnapshot(snap);
            Assert.AreEqual(eraAtSnap, duel.EraLog.Count, "Era log truncated by restore");
        }

        // Rebuild from seed + the first 149 replies with different live values: the logged Era values must win,
        // so the rebuilt duel reaches the same 150th prompt with the same messages.
        using (var duel = NewDeckDuel(4242))
        {
            duel.EraSource = (key, player, code) => 999;
            duel.ReplayEra(eraLog);
            duel.LoadScript("ocgcorechecks_stage.lua");
            var b = new RandomPlayer(duel, 0);
            b.Replay(log.GetRange(0, log.Count - 1), 0);
            Assert.AreEqual(hashA, b.Hash, "replay with logged Era values diverged");
            CollectionAssert.AreEqual(eraLog, duel.EraLog, "Era values seen by the rebuilt duel");
        }
        Assert.IsEmpty(scriptErrors, string.Join("\n", scriptErrors));
    }

    // OcgDuelHost: bot vs bot plays to a result; with a human seat it stops at that seat's prompts and continues
    // after Reply. Seat 1 moving first exercises the seat <-> core player mapping.
    [Test]
    public static void OcgCoreHostPlaysDuels()
    {
        Init();
        var mains = new[] { BlackwingMain, AltergeistMain };
        var extras = new[] { BlackwingExtra, AltergeistExtra };
        Assert.IsTrue(OcgDuelHost.Supports(BlackwingMain) && OcgDuelHost.Supports(AltergeistExtra), "test decks run on the core");
        Assert.IsFalse(OcgDuelHost.Supports(new uint[] { 50617 }), "ERA-only card id is not supported");

        int finished = 0;
        for (int i = 0; i < 6; i++)
        {
            using (var host = new OcgDuelHost((uint)(3000 + i), mains, extras, i % 2, true, true))
            {
                host.Advance();
                Assert.IsNull(host.Error, host.Error);
                Assert.IsTrue(host.Finished, "bot duel " + i + " did not finish");
                Assert.IsTrue(host.Winner >= -1 && host.Winner <= 2);
                bool turns = false;
                foreach (var e in host.Log) turns |= e.Kind == OcgMsg.NewTurn && e.Turn > 1;
                Assert.IsTrue(turns, "more than one turn played");
                finished++;
            }
        }
        Assert.AreEqual(6, finished);

        using (var host = new OcgDuelHost(77, mains, extras, 1, false, true))
        {
            int humanPrompts = 0, actions = 0;
            host.Advance();
            // The host's board includes the deck: the pile count and search prompts (deck card slots) depend on it.
            for (int seat = 0; seat < 2; seat++)
            {
                var pb = host.Board.Players[host.SeatToCore(seat)];
                Assert.Greater(pb.Deck.Count, 0, "deck read, seat " + seat);
                Assert.AreEqual(pb.DeckCount, pb.Deck.Count, "deck list matches the count, seat " + seat);
            }
            while (!host.Finished && humanPrompts < 5000)
            {
                Assert.IsTrue(host.AwaitingHuman, "host stopped without a human prompt");
                Assert.AreEqual(0, host.PromptSeat, "only seat 0 is human");
                humanPrompts++;
                if (host.Prompt.Kind == OcgPromptKind.IdleCommand) actions++;
                host.Reply(OcgSimpleBot.Choose(host.Prompt, host.Retries, actions, BlackwingMain));
                while (host.Step()) { }     // paced bot actions, run back to back here
            }
            Assert.IsTrue(host.Finished, "human-seat duel did not finish");
            Assert.Greater(humanPrompts, 0);
            Assert.IsNull(host.Error, host.Error);
        }
        Assert.IsEmpty(scriptErrors, string.Join("\n", scriptErrors));
    }

    // Campaign save path: CreateSave -> JSON round trip -> Restore reaches the same board and prompt; a save that no
    // longer replays (tampered here, a changed card / script in the game) is flagged and Restart starts over.
    [Test]
    public static void OcgCoreHostSaveRestore()
    {
        Init();
        var mains = new[] { BlackwingMain, AltergeistMain };
        var extras = new[] { BlackwingExtra, AltergeistExtra };
        OcgDuelSave save;
        OcgPromptKind kind;
        using (var host = new OcgDuelHost(901, mains, extras, 0, false, true) { Practice = true, FirstModule = "a", SecondModule = "b" })
        {
            host.Step();
            for (int i = 0; i < 60 && !host.Finished; i++)
            {
                if (host.AwaitingHuman) host.Reply(host.SuggestReply());
                else host.Step();
            }
            Assert.IsFalse(host.Finished, "duel ended too early for the check");
            save = host.CreateSave();
            kind = host.Prompt.Kind;
        }
        string json = Newtonsoft.Json.JsonConvert.SerializeObject(save);
        var loaded = Newtonsoft.Json.JsonConvert.DeserializeObject<OcgDuelSave>(json);
        Assert.AreEqual(save.replies.Count, loaded.replies.Count, "replies survive JSON");

        using (var restored = OcgDuelHost.Restore(loaded))
        {
            Assert.IsFalse(restored.RestoreFailed, "restore failed: " + restored.Error);
            Assert.AreEqual(kind, restored.Prompt.Kind, "same prompt after restore");
            Assert.AreEqual(save.replies.Count, restored.Replies.Count);
            Assert.IsTrue(restored.Practice);
            Assert.AreEqual("a", restored.FirstModule);
            // Keeps playing after the restore.
            for (int i = 0; i < 20 && !restored.Finished; i++)
            {
                if (restored.AwaitingHuman) restored.Reply(restored.SuggestReply());
                else restored.Step();
            }
            Assert.IsNull(restored.Error, restored.Error);
        }

        loaded.seed++;     // the replay no longer matches: the deck order differs
        using (var broken = OcgDuelHost.Restore(loaded))
        {
            Assert.IsTrue(broken.RestoreFailed, "a mismatching replay must be flagged");
            Assert.AreSame(loaded, broken.CreateSave(), "a failed restore keeps the original save");
            using (var fresh = OcgDuelHost.Restart(broken.RestoredFrom, 1234))
            {
                Assert.IsFalse(fresh.RestoreFailed);
                Assert.IsTrue(fresh.AwaitingHuman || fresh.BotTurn, "restarted duel is playable");
            }
        }
        Assert.IsEmpty(scriptErrors, string.Join("\n", scriptErrors));
    }

    // P4 Easy bot (OcgPlanner): lookahead must not disturb the real duel (planned duels still save / restore
    // exactly), and it should beat the simple bot with the same decks across seats and turn order.
    [Test]
    public static void OcgCorePlannerBeatsSimpleBot()
    {
        Init();
        var mains = new[] { BlackwingMain, AltergeistMain };
        var extras = new[] { BlackwingExtra, AltergeistExtra };
        int plannerWins = 0, simpleWins = 0, games = 0;
        long previews = 0;
        for (int i = 0; i < 12; i++)
        {
            int plannerSeat = i % 2;
            // Swap decks every other pair so neither side keeps the stronger deck.
            var m = (i / 2) % 2 == 0 ? mains : new[] { mains[1], mains[0] };
            var e = (i / 2) % 2 == 0 ? extras : new[] { extras[1], extras[0] };
            using (var host = new OcgDuelHost((uint)(7000 + i), m, e, (i / 4) % 2, true, true))
            {
                host.Level[1 - plannerSeat] = OcgBotLevel.Simple;
                host.Advance();
                Assert.IsNull(host.Error, host.Error);
                previews += host.Planner.Previews;
                if (host.Winner == plannerSeat) plannerWins++;
                else if (host.Winner == 1 - plannerSeat) simpleWins++;
                games++;

                // The reply log replays to the same result without the planner (lookahead left no trace).
                if (host.Finished)
                {
                    var save = host.CreateSave();
                    using (var replay = OcgDuelHost.Restore(save))
                        Assert.IsFalse(replay.RestoreFailed, "planned duel " + i + " does not replay");
                }
            }
        }
        UnityEngine.Debug.Log($"planner {plannerWins} : simple {simpleWins} of {games}, previews {previews}");
        Assert.Greater(previews, 0, "planner never previewed");
        Assert.Greater(plannerWins, simpleWins, $"planner {plannerWins} vs simple {simpleWins}");
        Assert.IsEmpty(scriptErrors, string.Join("\n", scriptErrors));
    }

    // P4 Medium bot (OcgTurnSearch): plans multi-step turns, the plan survives the background path, planned duels
    // still replay exactly, and it should beat Easy with the same decks across seats and turn order.
    [Test]
    public static void OcgCoreMediumBeatsEasy()
    {
        Init();
        var mains = new[] { BlackwingMain, AltergeistMain };
        var extras = new[] { BlackwingExtra, AltergeistExtra };
        int mediumWins = 0, easyWins = 0, plans = 0;
        for (int i = 0; i < 8; i++)
        {
            int mediumSeat = i % 2;
            var m = (i / 2) % 2 == 0 ? mains : new[] { mains[1], mains[0] };
            var e = (i / 2) % 2 == 0 ? extras : new[] { extras[1], extras[0] };
            using (var host = new OcgDuelHost((uint)(8000 + i), m, e, (i / 4) % 2, true, true))
            {
                host.Level[mediumSeat] = OcgBotLevel.Medium;
                host.TurnSearch.NodeBudget = 600;      // keeps the check quick
                host.ReplanTimeMs = 1500;
                host.PlanTimeMs = 1500;
                host.Step();
                for (int guard = 0; guard < 5000 && !host.Finished; guard++)
                {
                    host.BeginPlanning();               // the board's path: background plan, then Step
                    while (host.PlanPending) System.Threading.Thread.Sleep(1);
                    host.Step();
                }
                Assert.IsNull(host.Error, host.Error);
                Assert.IsTrue(host.Finished, "duel " + i + " did not finish");
                plans += host.PlansMade;
                if (host.Winner == mediumSeat) mediumWins++;
                else if (host.Winner == 1 - mediumSeat) easyWins++;
                using (var replay = OcgDuelHost.Restore(host.CreateSave()))
                    Assert.IsFalse(replay.RestoreFailed, "Medium duel " + i + " does not replay");
            }
        }
        UnityEngine.Debug.Log($"medium {mediumWins} : easy {easyWins} of 8, plans {plans}");
        Assert.Greater(plans, 0, "Medium never planned");
        Assert.GreaterOrEqual(mediumWins, easyWins, $"medium {mediumWins} vs easy {easyWins}");
        Assert.IsEmpty(scriptErrors, string.Join("\n", scriptErrors));
    }

    // Fog of war: after MaskHidden the viewer's own cards are untouched (deck contents kept, order shuffled), the
    // opponent's hidden cards are placeholders, public cards stay, and the masked duel keeps running.
    [Test]
    public static void OcgCoreMaskHidesOpponentCards()
    {
        Init();
        const uint MaskMonster = 0xE0000001u, MaskSpell = 0xE0000002u;
        using (var duel = NewDeckDuel(4321))
        {
            var player = new RandomPlayer(duel, 3);
            player.Run(60);
            var before = new OcgBoard();
            before.Read(duel, true);
            int viewer = 0, opp = 1;
            var ownHand = new List<uint>();
            foreach (var c in before.Players[viewer].Hand) ownHand.Add(c.Code);
            var ownDeck = new List<uint>();
            foreach (var c in before.Players[viewer].Deck) ownDeck.Add(c.Code);
            int oppHand = before.Players[opp].Hand.Count, oppDeck = before.Players[opp].Deck.Count;
            var oppFaceUp = new List<uint>();
            foreach (var c in before.Players[opp].MZone) if (c != null && c.FaceUp) oppFaceUp.Add(c.Code);

            duel.MaskHidden(viewer, 99);
            var after = new OcgBoard();
            after.Read(duel, true);
            var own = after.Players[viewer];
            var them = after.Players[opp];
            var handNow = new List<uint>();
            foreach (var c in own.Hand) handNow.Add(c.Code);
            CollectionAssert.AreEqual(ownHand, handNow, "viewer's hand untouched");
            var deckNow = new List<uint>();
            foreach (var c in own.Deck) deckNow.Add(c.Code);
            CollectionAssert.AreEquivalent(ownDeck, deckNow, "viewer's deck keeps its contents");
            Assert.AreEqual(oppHand, them.Hand.Count, "opponent hand size kept");
            Assert.AreEqual(oppDeck, them.Deck.Count, "opponent deck size kept");
            foreach (var c in them.Hand) Assert.IsTrue(c.FaceUp || c.Code == MaskMonster, "opponent hidden hand masked");
            foreach (var c in them.Deck) Assert.AreEqual(MaskMonster, c.Code, "opponent deck masked");
            foreach (var c in them.SZone) if (c != null && !c.FaceUp) Assert.AreEqual(MaskSpell, c.Code, "set spell/trap masked");
            foreach (var c in them.MZone) if (c != null && !c.FaceUp && c.Overlay.Count == 0) Assert.AreEqual(MaskMonster, c.Code, "set monster masked");
            var faceUpNow = new List<uint>();
            foreach (var c in them.MZone) if (c != null && c.FaceUp) faceUpNow.Add(c.Code);
            CollectionAssert.AreEqual(oppFaceUp, faceUpNow, "public cards stay");

            player.Run(80);     // the masked duel keeps running
            Assert.Less(player.Retries, 400);
        }
        Assert.IsEmpty(scriptErrors, string.Join("\n", scriptErrors));
    }

    // Regression: OcgBoard.Read recycles OcgCardInfo instances via a pool. Unqueried fields (e.g. CurrentCode under
    // DeckQuery, or Link/scales on non-Link/non-Pendulum cards) must be cleared rather than leaking from the previous
    // card that held that pooled instance.
    [Test]
    public static void OcgBoardPoolResetsUnqueriedFields()
    {
        Init();
        using (var duel = NewDeckDuel(9876))
        {
            var board = new OcgBoard();
            board.Read(duel, true);
            // Dirty every pooled card from the first Read so the next Read reuses them with stale scalar values.
            for (int p = 0; p < 2; p++)
            {
                var pb = board.Players[p];
                void Dirty(OcgCardInfo c)
                {
                    if (c == null) return;
                    c.CurrentCode = 48654323u;
                    c.Link = 4;
                    c.LinkMarker = 0x1ff;
                    c.LeftScale = 8;
                    c.RightScale = 8;
                    c.Attack = 9999;
                    c.Defense = 8888;
                    c.EquipTarget = 0x01020304u;
                    c.HasEquipTarget = true;
                }
                foreach (var c in pb.MZone) Dirty(c);
                foreach (var c in pb.SZone) Dirty(c);
                foreach (var c in pb.Hand) Dirty(c);
                foreach (var c in pb.Grave) Dirty(c);
                foreach (var c in pb.Removed) Dirty(c);
                foreach (var c in pb.Extra) Dirty(c);
                foreach (var c in pb.Deck) Dirty(c);
            }

            board.Read(duel, true);
            for (int p = 0; p < 2; p++)
            {
                var pb = board.Players[p];
                Assert.Greater(pb.Deck.Count, 0, "deck should be populated");
                foreach (var c in pb.Deck)
                {
                    Assert.AreNotEqual(0u, c.Code, "deck card should have its printed code");
                    Assert.AreEqual(0u, c.CurrentCode, "deck card must not inherit stale CurrentCode");
                    Assert.AreEqual(0u, c.Link, "deck card must not inherit stale Link");
                    Assert.AreEqual(0u, c.LinkMarker, "deck card must not inherit stale LinkMarker");
                    Assert.AreEqual(0u, c.LeftScale, "deck card must not inherit stale LeftScale");
                    Assert.AreEqual(0u, c.RightScale, "deck card must not inherit stale RightScale");
                    Assert.AreEqual(0, c.Attack, "deck card must not inherit stale Attack");
                    Assert.AreEqual(0, c.Defense, "deck card must not inherit stale Defense");
                    Assert.IsFalse(c.HasEquipTarget, "deck card must not inherit stale HasEquipTarget");
                    Assert.AreEqual(0u, c.EquipTarget, "deck card must not inherit stale EquipTarget");
                }
                foreach (var c in pb.Hand)
                {
                    if ((c.Flags & OcgBoard.QueryLink) == 0)
                    {
                        Assert.AreEqual(0u, c.Link, "non-link card must not inherit stale Link");
                        Assert.AreEqual(0u, c.LinkMarker, "non-link card must not inherit stale LinkMarker");
                    }
                    if ((c.Flags & OcgBoard.QueryAlias) == 0)
                        Assert.AreEqual(0u, c.CurrentCode, "card without QueryAlias must not inherit stale CurrentCode");
                }
            }
        }
    }

    static void AssertCard(OcgCardInfo c, uint code, byte location, int sequence, byte position)
    {
        Assert.IsNotNull(c, "card " + code);
        Assert.AreEqual(code, c.Code);
        Assert.AreEqual(location, c.Location, "location of " + code);
        Assert.AreEqual(sequence, c.Sequence, "sequence of " + code);
        Assert.AreEqual(position, c.Position, "position of " + code);
    }

    // Snapshot mid-duel -> play on -> restore -> play a different line -> restore -> replay the first line:
    // every message byte must match.
    [Test]
    public static void OcgCoreSnapshotRestoreIsExact()
    {
        Init();
        int tested = 0;
        for (int i = 0; i < 8; i++)
        {
            using (var duel = NewDeckDuel((uint)(500 + i)))
            {
                var a = new RandomPlayer(duel, i);
                a.Run(40);
                if (a.Done) continue;
                byte[] snap = duel.SaveSnapshot();
                var atSnap = a.Mark();
                a.Run(3000);
                if (!a.Ended) continue;    // capped runs end with an unprocessed response

                duel.LoadSnapshot(snap);
                new RandomPlayer(duel, 9000 + i, atSnap.prompt).Run(3000);
                duel.LoadSnapshot(snap);

                var b = new RandomPlayer(duel, 0, atSnap.prompt) { Hash = atSnap.hash };
                b.Replay(a.Log, atSnap.logCount);
                Assert.AreEqual(a.Hash, b.Hash, "duel " + i + " diverged after restore");
                tested++;
            }
        }
        Assert.Greater(tested, 0, "no duel reached the end");
        Assert.IsEmpty(scriptErrors, string.Join("\n", scriptErrors));
    }

    static OcgDuel NewDeckDuel(uint seed)
    {
        var duel = OcgDuel.Create(seed);
        duel.SetPlayer(0, 8000, 5, 1);
        duel.SetPlayer(1, 8000, 5, 1);
        var rng = new Random((int)seed);
        duel.AddDeck(0, Shuffled(BlackwingMain, rng), BlackwingExtra);
        duel.AddDeck(1, Shuffled(AltergeistMain, rng), AltergeistExtra);
        duel.Start();
        return duel;
    }

    static uint[] Shuffled(uint[] src, Random rng)
    {
        var a = (uint[])src.Clone();
        for (int i = a.Length - 1; i > 0; i--) { int j = rng.Next(i + 1); uint t = a[i]; a[i] = a[j]; a[j] = t; }
        return a;
    }

    // Random legal player for both seats (test only), answering through OcgPrompt reply builders.
    sealed class RandomPlayer
    {
        readonly OcgDuel duel;
        readonly Random rng;
        public ulong Hash = 14695981039346656037UL;
        public readonly List<OcgReply> Log = new List<OcgReply>();
        public readonly OcgPrompt Prompt = new OcgPrompt();
        public readonly HashSet<OcgPromptKind> KindsSeen = new HashSet<OcgPromptKind>();
        public bool Ended;
        public bool Done => Ended || Retries > 400;
        public int Retries, Responses;
        public int StageAsks, StageNotifies, RecoverHits;   // stage event check
        byte[] prompt = new byte[0];
        List<OcgReply> replay;
        int replayPos;
        readonly List<int> picks = new List<int>();
        readonly List<OcgPlace> places = new List<OcgPlace>();

        public RandomPlayer(OcgDuel duel, int seed, byte[] lastPrompt = null)
        {
            this.duel = duel;
            rng = new Random(seed);
            if (lastPrompt != null) prompt = lastPrompt;
        }

        public (ulong hash, int logCount, byte[] prompt) Mark() => (Hash, Log.Count, prompt);

        public void Replay(List<OcgReply> log, int from)
        {
            replay = log;
            replayPos = from;
            Run(int.MaxValue);
        }

        public void RunUntilPrompt()
        {
            while (!Ended)
            {
                Step();
                if (duel.Waiting) { Assert.IsTrue(Prompt.Parse(prompt, 0), "prompt parse"); return; }
            }
        }

        public void Run(int maxResponses)
        {
            long target = (long)Responses + maxResponses;
            while (!Done && Responses < target)
            {
                Step();
                if (Ended) return;
                if (duel.Waiting)
                {
                    if (replay != null && replayPos >= replay.Count) return;
                    Respond();
                }
            }
        }

        void Step()
        {
            duel.Process();
            byte[] b = duel.Buffer;
            for (int i = 0; i < duel.Length; i++) { Hash ^= b[i]; Hash *= 1099511628211UL; }
            int o = 0;
            while (o < duel.Length)
            {
                int len = OcgMsg.Length(b, o);
                Assert.Greater(len, 0, "unknown message " + b[o]);
                byte id = b[o];
                if (id == OcgMsg.Win) Ended = true;
                if (id == OcgMsg.StageNotify)
                {
                    Assert.AreEqual("standby", OcgStage.ReadNotify(b, o, out int player, null));
                    Assert.Less(player, 2);
                    StageNotifies++;
                }
                if (id == OcgMsg.Recover && (b[o + 2] | (b[o + 3] << 8) | (b[o + 4] << 16) | (b[o + 5] << 24)) == 62) RecoverHits++;
                if (id == OcgMsg.Retry) Retries++;
                else if (OcgMsg.IsPrompt(id)) { prompt = new byte[len]; Array.Copy(b, o, prompt, 0, len); }
                o += len;
            }
            Assert.AreEqual(duel.Length, o, "message parse overrun");
            if (duel.Ended) Ended = true;
        }

        void Reply(OcgReply r) { Log.Add(r); duel.Respond(r); }
        int R(int n) => rng.Next(Math.Max(1, n));

        void Respond()
        {
            Responses++;
            if (replay != null) { Reply(replay[replayPos++]); return; }
            var p = Prompt;
            Assert.IsTrue(p.Parse(prompt, 0), "prompt parse " + prompt[0]);
            KindsSeen.Add(p.Kind);
            switch (p.Kind)
            {
                case OcgPromptKind.BattleCommand:
                {
                    int n = p.Activatable.Count + p.Attackers.Count;
                    if (n == 0 || R(4) == 0) { if (p.CanEndPhase) { Reply(p.EndPhase()); return; } if (p.CanMain2) { Reply(p.Main2()); return; } }
                    if (n == 0) { Reply(p.EndPhase()); return; }
                    int k = R(n);
                    Reply(k < p.Activatable.Count ? p.Activate(k) : p.Attack(k - p.Activatable.Count));
                    return;
                }
                case OcgPromptKind.IdleCommand:
                {
                    int n = p.Summonable.Count + p.SpSummonable.Count + p.MSettable.Count + p.SSettable.Count + p.Activatable.Count;
                    if (n == 0 || R(6) == 0) { if (p.CanBattlePhase && R(2) == 0) { Reply(p.BattlePhase()); return; } if (p.CanEndPhase) { Reply(p.EndPhase()); return; } }
                    if (n == 0) { Reply(p.CanBattlePhase ? p.BattlePhase() : p.EndPhase()); return; }
                    int k = R(n);
                    if (k < p.Summonable.Count) { Reply(p.Summon(k)); return; }
                    k -= p.Summonable.Count;
                    if (k < p.SpSummonable.Count) { Reply(p.SpSummon(k)); return; }
                    k -= p.SpSummonable.Count;
                    if (k < p.MSettable.Count) { Reply(p.SetMonster(k)); return; }
                    k -= p.MSettable.Count;
                    if (k < p.SSettable.Count) { Reply(p.SetSpellTrap(k)); return; }
                    Reply(p.Activate(k - p.SSettable.Count));
                    return;
                }
                case OcgPromptKind.EffectYesNo: case OcgPromptKind.YesNo: Reply(R(2) == 0 ? p.Yes() : p.No()); return;
                case OcgPromptKind.Option: case OcgPromptKind.AnnounceNumber: Reply(p.Choose(R(p.Values.Count))); return;
                case OcgPromptKind.SelectCard:
                {
                    int k = Math.Min(p.Cards.Count, p.Min + R(p.Max - p.Min + 1));
                    Shuffle(p.Cards.Count, k);
                    Reply(p.Select(picks));
                    return;
                }
                case OcgPromptKind.SelectTribute:
                {
                    Shuffle(p.Cards.Count, p.Cards.Count);
                    int sum = 0, take = 0;
                    while (take < picks.Count && sum < p.Min && take < p.Max) sum += p.Cards[picks[take++]].Param;
                    picks.RemoveRange(take, picks.Count - take);
                    Reply(p.Select(picks));
                    return;
                }
                case OcgPromptKind.SelectUnselect:
                    if ((p.Finishable || p.Cancelable) && (p.Cards.Count == 0 || R(3) == 0)) { Reply(p.Finish()); return; }
                    Reply(p.Cards.Count > 0 ? p.Pick(R(p.Cards.Count)) : p.Pick(p.Cards.Count + R(p.Selected.Count)));
                    return;
                case OcgPromptKind.SelectChain:
                {
                    for (int i = 0; i < p.Activatable.Count; i++) if (p.Activatable[i].Forced) { Reply(p.Chain(i)); return; }
                    Reply(p.Activatable.Count > 0 && R(2) == 0 ? p.Chain(R(p.Activatable.Count)) : p.Pass());
                    return;
                }
                case OcgPromptKind.SelectPlace: case OcgPromptKind.SelectDisfield:
                {
                    p.AvailablePlaces(places);
                    var chosen = new List<OcgPlace>();
                    for (int c = 0; c < Math.Max(1, p.Count) && places.Count > 0; c++)
                    {
                        int k = R(places.Count);
                        chosen.Add(places[k]);
                        places.RemoveAt(k);
                    }
                    Reply(p.Place(chosen));
                    return;
                }
                case OcgPromptKind.SelectPosition:
                {
                    var bits = new List<int>();
                    for (int bit = 0; bit < 4; bit++) if ((p.Mask & (1u << bit)) != 0) bits.Add(1 << bit);
                    Reply(p.Position(bits[R(bits.Count)]));
                    return;
                }
                case OcgPromptKind.SelectCounter:
                {
                    var take = new int[p.Cards.Count];
                    int left = p.Count;
                    for (int guard = 0; left > 0 && guard < 1000; guard++)
                    {
                        int i = R(take.Length);
                        if (take[i] < p.Cards[i].Param) { take[i]++; left--; }
                    }
                    Reply(p.RemoveCounters(take));
                    return;
                }
                case OcgPromptKind.SelectSum: ReplySum(p); return;
                case OcgPromptKind.SortCard: Reply(p.SortDefault()); return;
                case OcgPromptKind.RockPaperScissors: Reply(p.Hand(1 + R(3))); return;
                case OcgPromptKind.AnnounceRace: case OcgPromptKind.AnnounceAttribute:
                {
                    uint v = 0; int count = p.Count;
                    for (int bit = 0; bit < 32 && count > 0; bit++) if ((p.Mask & (1u << bit)) != 0) { v |= 1u << bit; count--; }
                    Reply(p.Announce(v));
                    return;
                }
                case OcgPromptKind.AnnounceCard: Reply(p.Announce(BlackwingMain[R(BlackwingMain.Length)])); return;
                case OcgPromptKind.StageAsk:
                    Assert.AreEqual("bless", p.StageId);
                    Assert.AreEqual(2, p.Count);
                    Assert.AreEqual(1, p.BotDefault);
                    Assert.AreEqual(62u, p.Values[0], "Era.Get value passed as a Stage.Ask param");
                    StageAsks++;
                    Reply(p.Choose(R(p.Count)));
                    return;
                default: Assert.Fail("no responder for " + p.Kind); return;
            }
        }

        // Random subsets until one satisfies the core's sum rule (exact sum with min/max count, or at-least).
        void ReplySum(OcgPrompt p)
        {
            for (int attempt = 0; attempt < 200; attempt++)
            {
                Shuffle(p.Cards.Count, p.Cards.Count);
                var chosen = new List<int>();
                foreach (int i in picks)
                {
                    if (p.SumExact && chosen.Count >= p.Max) break;
                    chosen.Add(i);
                    var ps = new List<int>();
                    foreach (var m in p.Selected) ps.Add(m.Param);
                    foreach (var c in chosen) ps.Add(p.Cards[c].Param);
                    bool ok = p.SumExact ? chosen.Count >= p.Min && SumExact(ps, p.SumTarget) : SumAtLeast(ps, p.SumTarget);
                    if (ok) { Reply(p.Select(chosen)); return; }
                }
            }
            Reply(p.Select(new List<int>()));
        }

        static void Params(int v, out int a, out int b) { a = v & 0xffff; b = (v >> 16) & 0xffff; }
        static bool SumExact(List<int> ps, int acc) => Check(ps, 0, acc, 0xffff);
        static bool Check(List<int> ps, int idx, int acc, int opmin)
        {
            if (acc == 0 || idx == ps.Count) return false;
            Params(ps[idx], out int o1, out int o2);
            if (idx == ps.Count - 1) return (acc == o1 && acc + opmin > o1) || (o2 != 0 && acc == o2 && acc + opmin > o2);
            return (acc > o1 && Check(ps, idx + 1, acc - o1, Math.Min(o1, opmin))) || (o2 > 0 && acc > o2 && Check(ps, idx + 1, acc - o2, Math.Min(o2, opmin)));
        }
        static bool SumAtLeast(List<int> ps, int acc)
        {
            int sum = 0, mx = 0, mn = int.MaxValue;
            foreach (var v in ps) { Params(v, out int o1, out int o2); int ms = (o2 != 0 && o2 < o1) ? o2 : o1; sum += ms; mx += Math.Max(o1, o2); if (ms < mn) mn = ms; }
            return mx >= acc && sum - mn < acc;
        }

        // picks = k random distinct indices from 0..n-1
        void Shuffle(int n, int k)
        {
            picks.Clear();
            for (int i = 0; i < n; i++) picks.Add(i);
            for (int i = n - 1; i > 0; i--) { int j = rng.Next(i + 1); int t = picks[i]; picks[i] = picks[j]; picks[j] = t; }
            if (k < n) picks.RemoveRange(k, n - k);
        }
    }
}
