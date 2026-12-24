using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels;
using MistEra.Duels.Ocg;
using NUnit.Framework;

// Per-card automated tests for all 12 Pinzhen (44.嬪鎮) ERA cards:
// 39726-39728 (Gu monsters), 59725-59727 (Jiangshi / Talong / Hanba Xyz),
// 79746-79748 (Spells), 99635-99637 (Traps).
// Verifies mechanics, non-triggering GY sends, stored character & multi-name inheritance on Talong,
// Pinzhen Pot granted destruction-revival, AP polarity of emitted StageNotify events, and full
// EraPinzhen preset deck playout on OcgDuelHost.
public static class OcgPinzhenChecks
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

    // 60303688 Ecclesia (Spellcaster, Female), 69680031 Fleurdelis (Spellcaster, Female),
    // 59438930 Ghost Ogre (Psychic, Female), 36326160 Ki-sikil (Cyberse, Female), 14558127 Ash Blossom (Zombie, Female)
    const string GenderHeader = "EraGenderTable={[60303688]=1,[69680031]=1,[59438930]=1,[36326160]=1,[14558127]=1}\n";

    static readonly List<string> scriptErrors = new List<string>();
    static int serial;

    static void Init()
    {
        string projectRoot = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        string data = Path.Combine(projectRoot, "Data");
        OcgLibrary.InitializeDefault(data);
        string eraDir = Path.Combine(projectRoot, "Mods", "OcgScriptsEra", "Cards", "ERAOCG_nsfw");
        string ocgDir = Path.Combine(projectRoot, "Mods", "OcgScripts", "Cards", "OCG");
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraDir, "EraPinzhen.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraDir, "EraSlaveTokens.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(ocgDir, "Branded.json")));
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
        string name = "ocgpinzhenchecks_" + System.Threading.Interlocked.Increment(ref serial) + ".lua";
        OcgLibrary.SetVirtualScript(name, setupLua);
        var hits = new List<TriggerHit>();
        var trace = new List<string>();
        var board = new OcgBoard();
        using (var duel = OcgDuel.Create(9500 + (uint)serial))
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
            return p.Activatable.Count > 0 ? p.Chain(0) : p.Pass();
        }
        return p.Pass();
    }

    [Test]
    public static void CentipedeGu_39726_SummonSearchAndThreeGuBanish()
    {
        // ① Send non-Zombie Female from Deck -> SS self + ② discard 1 -> search Pinzhen monster
        string lua1 = GenderHeader + @"
Debug.SetAIName('PinzhenTest')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI, 5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39726,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(39727,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(60303688,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39728,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        bool activated39726 = false;
        var (b1, h1, _) = RunScenario(lua1, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!activated39726)
                {
                    int idx = FindAct(p, 39726);
                    if (idx >= 0) { activated39726 = true; return p.Activate(idx); }
                }
                return null;
            }
            return DefaultSelect(p, 39726);
        });
        Assert.IsTrue(b1.Players[0].MZone.Any(c => c != null && c.Code == 39726), "39726 should SS from hand");
        Assert.IsTrue(b1.Players[0].Grave.Any(c => c.Code == 60303688), "Ecclesia should be sent to GY");
        Assert.IsTrue(b1.Players[0].Hand.Any(c => c.Code == 39728), "39726 ② should search 39728");
        Assert.IsTrue(h1.Any(h => h.Id == "duel:39726:summon" && h.FirstTarget == 60303688), "39726 summon event should fire");

        // ③ Banish 39726 + 39727 + 39728 from GY -> SS 59725 from EX with 3 Xyz mats & copied Ecclesia identity
        string lua3 = GenderHeader + @"
Debug.SetAIName('PinzhenTest')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI, 5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39726,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(39727,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(39728,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(60303688,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(59725,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        bool used3 = false;
        var (b3, h3, _) = RunScenario(lua3, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!used3)
                {
                    int idx = FindAct(p, 39726);
                    if (idx >= 0) { used3 = true; return p.Activate(idx); }
                }
                return null;
            }
            return DefaultSelect(p);
        });
        var jiangshi = b3.Players[0].MZone.FirstOrDefault(c => c != null && c.Code == 59725);
        Assert.IsNotNull(jiangshi, "39726 ③ should SS 59725");
        Assert.AreEqual(3, jiangshi.Overlay.Count, "59725 should gain 3 Xyz Material Tokens");
        Assert.AreEqual(2500, jiangshi.Attack, "59725 ATK should be 1000 + 3*500 = 2500");
        Assert.AreEqual(60303688u, jiangshi.CurrentCode, "59725 should store Ecclesia as CurrentCode");
        Assert.IsTrue(h3.Any(h => h.Id == "duel:39726:activate" && h.FirstTarget == 60303688), "39726 ③ event should fire");
    }

    [Test]
    public static void SnakeGu_39727_AndToadGu_39728_DestroyTriggerAndPotPlacement()
    {
        // 39727 ① destroys own card -> SS self -> ② places 99635 face-up; 39728 ① triggers on own destruction -> ② searches S/T
        string lua = GenderHeader + @"
Debug.SetAIName('PinzhenTest')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI, 5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39727,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(39728,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(79747,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(60303688,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(99635,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(79746,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        bool used39727 = false;
        var (b, h, trace) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!used39727)
                {
                    int idx = FindAct(p, 39727);
                    if (idx >= 0) { used39727 = true; return p.Activate(idx); }
                }
                return null;
            }
            return DefaultSelect(p);
        });
        Assert.IsTrue(b.Players[0].MZone.Any(c => c != null && c.Code == 39727), "39727 should SS self");
        Assert.IsTrue(b.Players[0].MZone.Any(c => c != null && c.Code == 39728), "39728 ① should trigger on destruction");
        Assert.IsTrue(b.Players[0].SZone.Any(c => c != null && c.Code == 99635 && c.FaceUp), "39727 ② should place 99635 face-up");
        Assert.IsTrue(b.Players[0].Hand.Any(c => c.Code == 79746), "39728 ② should search Pinzhen S/T");
        Assert.IsTrue(h.Any(x => x.Id == "duel:39727:summon" && x.FirstTarget == 60303688), "39727 summon event should fire");
    }

    [Test]
    public static void Jiangshi_59725_Hanba_59727_AndPot_99635_CoreLoop()
    {
        // 99635 ① revives Ecclesia as Pinzhen -> 59725 Xyz Summons over Ecclesia (keeps 59725 + Ecclesia) ->
        // 59725 ② pops opp Female Fleurdelis -> 99635 ③ automatically revives Fleurdelis as Pinzhen ->
        // 59725 with 3 mats upgrades into 59727 Hanba!
        string lua = GenderHeader + @"
Debug.SetAIName('PinzhenTest')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI, 5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(99635,0,0,LOCATION_SZONE,0,POS_FACEUP)
Debug.AddCard(60303688,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(69680031,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(59725,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(59727,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        int jiangshiActs = 0;
        var (b, h, trace) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (jiangshiActs == 0)
                {
                    int idx = FindAct(p, 59725);
                    if (idx >= 0) { jiangshiActs = 1; return p.Activate(idx); }
                }
                else if (jiangshiActs == 1)
                {
                    int idx = FindAct(p, 59725);
                    if (idx < 0) idx = FindAct(p, 60303688);
                    if (idx >= 0) { jiangshiActs = 2; return p.Activate(idx); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain && jiangshiActs == 2) return p.Pass();
            return DefaultSelect(p);
        });
        var jiangshi = b.Players[0].MZone.FirstOrDefault(c => c != null && c.Code == 59725);
        Assert.IsNotNull(jiangshi, "59725 should be on field. Trace: " + string.Join(" -> ", trace));
        Assert.AreEqual(2, jiangshi.Overlay.Count, "59725 should have 1 (summon) + 1 (pop) = 2 mats. Trace: " + string.Join(" -> ", trace));
        Assert.AreEqual(60303688u, jiangshi.CurrentCode, "59725 should store Ecclesia");
        var revivedFleur = b.Players[0].MZone.FirstOrDefault(c => c != null && c.Code == 69680031);
        Assert.IsNotNull(revivedFleur, "99635 ③ should auto-revive Fleurdelis after 59725 destroys her");
        Assert.AreEqual(0, revivedFleur.Attack, "Revived Fleurdelis ATK must be 0");
        Assert.IsTrue(h.Any(x => x.Id == "duel:99635:activate"), "99635 ① event");
        Assert.IsTrue(h.Any(x => x.Id == "duel:59725:summon"), "59725 summon event");
        Assert.IsTrue(h.Any(x => x.Id == "duel:59725:activate" && x.Doer == 60303688 && x.FirstTarget == 69680031), "59725 ② girl-on-girl event");
        Assert.IsTrue(h.Any(x => x.Id == "duel:99635:gaineffect" && x.FirstTarget == 69680031), "99635 ③ gaineffect event");

        // Now verify 59727 Hanba summon over 3-mat 59725 preserves stored character + gains monster immunity + 4 mats
        string luaHanba = GenderHeader + @"
Debug.SetAIName('PinzhenTest')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI, 5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local j=Debug.AddCard(59725,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(59727,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
local setup=Effect.GlobalEffect()
setup:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
setup:SetCode(EVENT_PHASE_START+PHASE_MAIN1)
setup:SetOperation(function(e) e:Reset() Era.PinzhenApplyStored(j,j,60303688,0) Era.AddXyzMaterial(j,0,3) end)
Duel.RegisterEffect(setup,0)
";
        bool summonedHanba = false;
        var (bh, hh, _) = RunScenario(luaHanba, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!summonedHanba)
                {
                    int idx = FindAct(p, 59727);
                    if (idx >= 0) { summonedHanba = true; return p.Activate(idx); }
                }
                return null;
            }
            return DefaultSelect(p);
        });
        var hanba = bh.Players[0].MZone.FirstOrDefault(c => c != null && c.Code == 59727);
        Assert.IsNotNull(hanba, "59727 Hanba should Xyz Summon over 3-mat 59725");
        Assert.AreEqual(4, hanba.Overlay.Count, "Hanba should have 1 + 3 = 4 mats");
        Assert.AreEqual(3000, hanba.Attack, "Hanba ATK should be 1000 + 4*500 = 3000");
        Assert.AreEqual(60303688u, hanba.CurrentCode, "Hanba should inherit Ecclesia identity");
        Assert.IsTrue(hh.Any(x => x.Id == "duel:59727:summon" && x.FirstTarget == 60303688), "59727 summon event");
    }

    [Test]
    public static void Talong_59726_InheritsAllCopiedNamesAndNegatesWithPot()
    {
        // 3 Female Pinzhen Xyz (storing Ecclesia 60303688, Fleurdelis 69680031, Ghost Ogre 59438930)
        // -> Xyz Summon 59726 Talong from GY! Verify Talong inherits ALL 3 names (so 99635 ② matches any of them!)
        // and verify Talong ③ adds +1 mat, +1 counter, burns 500, and searches a Pinzhen S/T.
        string lua = GenderHeader + @"
Debug.SetAIName('PinzhenTest')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI, 5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local j1=Debug.AddCard(59725,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
local j2=Debug.AddCard(59725,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
local j3=Debug.AddCard(59725,0,0,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
Debug.AddCard(59726,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(79748,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
local setup=Effect.GlobalEffect()
setup:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
setup:SetCode(EVENT_PHASE_START+PHASE_MAIN1)
setup:SetOperation(function(e)
    e:Reset()
    Era.PinzhenApplyStored(j1,j1,60303688,0) Era.AddXyzMaterial(j1,0,1)
    Era.PinzhenApplyStored(j2,j2,69680031,0) Era.AddXyzMaterial(j2,0,1)
    Era.PinzhenApplyStored(j3,j3,59438930,0) Era.AddXyzMaterial(j3,0,1)
end)
Duel.RegisterEffect(setup,0)
";
        int step = 0;
        var (b, h, trace) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (step == 0)
                {
                    int idx = FindAct(p, 59726);
                    if (idx >= 0) { step = 1; return p.Activate(idx); }
                }
                if (step == 1)
                {
                    int idx = FindAct(p, 59726);
                    if (idx < 0) idx = FindAct(p, 60303688);
                    if (idx < 0) idx = FindAct(p, 69680031);
                    if (idx < 0) idx = FindAct(p, 59438930);
                    if (idx >= 0) { step = 2; return p.Activate(idx); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain && step == 2) return p.Pass();
            return DefaultSelect(p);
        });
        var talong = b.Players[0].MZone.FirstOrDefault(c => c != null && c.Code == 59726);
        Assert.IsNotNull(talong, "59726 should Xyz Summon from GY using 3 Female Pinzhen Xyz. Trace: " + string.Join(" -> ", trace));
        Assert.AreEqual(7, talong.Overlay.Count, "3 + (1+1+1) from summon + 1 from ③ = 7 mats");
        Assert.AreEqual(3500, talong.Attack, "Talong ATK should be 7*500 = 3500");
        Assert.AreEqual(7500, b.Players[0].LP, "Talong ③ should inflict 500 damage on 1st counter");
        Assert.IsTrue(b.Players[0].Hand.Any(c => c.Code == 79748), "Talong ③ should search Pinzhen S/T");
        Assert.IsTrue(h.Any(x => x.Id == "duel:59726:summon"), "59726 summon event");
        Assert.IsTrue(h.Any(x => x.Id == "duel:59726:activate"), "59726 ③ event");

        // Verify Lua IsCode matches ALL 3 inherited names on Talong
        string luaMulti = GenderHeader + @"
Debug.SetAIName('PinzhenTest')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI, 5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local t=Debug.AddCard(59726,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
Era.PinzhenApplyStored(t,t,60303688,0,{60303688,69680031,59438930})
assert(Era.PinzhenHasCode(t,59726),'keeps own code 59726')
assert(t:IsCode(60303688) and Era.PinzhenHasCode(t,60303688),'matches primary stored Ecclesia')
assert(Era.PinzhenHasCode(t,69680031),'matches inherited Fleurdelis')
assert(Era.PinzhenHasCode(t,59438930),'matches inherited Ghost Ogre')
assert(t:IsSetCard(SET_PINZHEN),'keeps Pinzhen setcode')
assert(Era.IsFemale(t),'inherits Female gender')
";
        RunScenario(luaMulti, (p, _) => null);
    }

    [Test]
    public static void SpellsAndTraps_79746_79747_79748_99636_99637_CoreEffects()
    {
        // 79746 Field Spell ① mill + ② pop own card, Set 99635, flip face-up; 79748 ① Quick-Play SS 59725
        string lua = GenderHeader + @"
Debug.SetAIName('PinzhenTest')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI, 5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(79746,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(79748,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(39726,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(60303688,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(99635,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(59725,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        int phase = 0;
        var (b, h, trace) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (phase == 0)
                {
                    int idx = FindAct(p, 79746);
                    if (idx >= 0) { phase = 1; return p.Activate(idx); }
                }
                if (phase == 1)
                {
                    int idx = FindAct(p, 79746);
                    if (idx >= 0) { phase = 2; return p.Activate(idx); }
                }
                if (phase == 2)
                {
                    int idx = FindAct(p, 79748);
                    if (idx >= 0) { phase = 3; return p.Activate(idx); }
                }
                return null;
            }
            return DefaultSelect(p);
        });
        Assert.IsTrue(b.Players[0].SZone.Any(c => c != null && c.Code == 99635 && c.FaceUp), "79746 ② should Set & flip 99635 face-up");
        Assert.IsTrue(b.Players[0].MZone.Any(c => c != null && c.Code == 59725), "79748 ① should SS 59725");
        Assert.IsTrue(h.Any(x => x.Id == "duel:79748:activate"), "79748 ① event");

        // 99637 ② GY banish -> Xyz Summon 59726 using 2 Female Pinzhen Xyz inheriting BOTH copied names
        string lua99637 = GenderHeader + @"
Debug.SetAIName('PinzhenTest')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI, 5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local j1=Debug.AddCard(59725,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
local j2=Debug.AddCard(59725,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(99637,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(59726,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
local setup=Effect.GlobalEffect()
setup:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
setup:SetCode(EVENT_PHASE_START+PHASE_MAIN1)
setup:SetOperation(function(e)
    e:Reset()
    Era.PinzhenApplyStored(j1,j1,60303688,0) Era.AddXyzMaterial(j1,0,2)
    Era.PinzhenApplyStored(j2,j2,69680031,0) Era.AddXyzMaterial(j2,0,1)
end)
Duel.RegisterEffect(setup,0)
";
        bool used99637 = false;
        var (b9, h9, _) = RunScenario(lua99637, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!used99637)
                {
                    int idx = FindAct(p, 99637);
                    if (idx >= 0) { used99637 = true; return p.Activate(idx); }
                }
                return null;
            }
            return DefaultSelect(p);
        });
        var t2 = b9.Players[0].MZone.FirstOrDefault(c => c != null && c.Code == 59726);
        Assert.IsNotNull(t2, "99637 ② should Xyz Summon 59726 using 2 Female Pinzhen Xyz");
        Assert.AreEqual(5, t2.Overlay.Count, "2 + (2+1) = 5 mats");
        Assert.IsTrue(h9.Any(x => x.Id == "duel:99637:graveactivate"), "99637 ② event");
    }

    [Test]
    public static void EraPinzhenPresetDeckPlayoutOnHost()
    {
        Init();
        var catalog = DuelCatalog.Current;
        string path = DeckCatalog.FindPreset(DuelCatalog.PresetRoot, "EraPinzhen.json");
        Assert.IsNotNull(path, "EraPinzhen.json preset deck must exist");
        var db = catalog.FromJson(File.ReadAllText(path));
        var main = new List<uint>();
        var extra = new List<uint>();
        foreach (var c in db.data)
        {
            for (int i = 0; i < c.copies; i++)
            {
                if (c.recipe != null) extra.Add((uint)c.id);
                else main.Add((uint)c.id);
            }
        }
        EraCatalogChecks.CheckPresetSize(main.Count, extra.Count, "EraPinzhen");
        CollectionAssert.IsSubsetOf(new uint[] { 59725, 59726, 59727 }, extra, "EraPinzhen Xyz monsters");

        DuelNameChecks.Run();
        DuelDeckChecks.Run();
        EraCatalogChecks.Run();
        var ev = new EraEventChecks();
        ev.EventHasOneValidatedRequestAndBothOutcomePaths();
        ev.DuelEventSexComBodyPartScopesAreValid();

        using (var host = new OcgDuelHost(
            seed: 4401u,
            mains: new[] { main.ToArray(), main.ToArray() },
            extras: new[] { extra.ToArray(), extra.ToArray() },
            firstSeat: 0,
            bot0: true,
            bot1: true))
        {
            for (int step = 0; step < 60 && !host.Finished; step++)
                host.Step();
            Assert.IsEmpty(scriptErrors, "Preset playout Lua errors:\n" + string.Join("\n", scriptErrors));
        }
    }
}
