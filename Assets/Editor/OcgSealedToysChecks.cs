using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public static class OcgSealedToysChecks
{
    const string Setup = @"
EraGenderTable={[39607]=1,[39608]=2,[39609]=2}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function m(id,i,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_MZONE,i or 0,POS_FACEUP_ATTACK,true) end
local function h(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_HAND,0,POS_FACEUP) end
local function g(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_GRAVE,0,POS_FACEUP,true) end
local function x(id) return Debug.AddCard(id,0,0,LOCATION_EXTRA,0,POS_FACEDOWN) end
local function d(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_DECK,0,POS_FACEDOWN) end
local function st(id,i,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,i or 0,POS_FACEUP,true) end
";
    static string Init()
    {
        string root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        OcgLibrary.InitializeDefault(Path.Combine(root, "Data"));
        string mod = Path.Combine(root, "Mods", "OcgScriptsEra");
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(mod, "Cards", "ERAOCG_nsfw", "EraSealedToys.json")));
        foreach (string module in new[] { "EraSugarRush", "EraSlaveTokens" })
            OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(mod, "Cards", "ERAOCG_nsfw", module + ".json")));
        return mod;
    }

    internal static OcgPlayerBoard[] Play(string setup, uint action, uint trigger = 0, bool monster = false,
        bool end = false, string notice = null, int target = 0, int intensity = 0, string verify = null, int win = 0)
    {
        Init();
        string script = "toy_sugar_" + action + ".lua";
        var errors = new List<string>();
        var args = new List<int>();
        int matches = 0;
        void Capture(IntPtr handle, string text) => errors.Add(text);
        OcgLibrary.ScriptError += Capture;
        OcgLibrary.SetVirtualScript(script, Setup + setup + "\nDebug.ReloadFieldEnd()");
        try
        {
            using var duel = OcgDuel.Create(490 + action);
            Assert.IsTrue(duel.LoadScript(script), string.Join("\n", errors));
            duel.Start();
            var p = new OcgPrompt();
            bool done = action == 0;
            for (int n = 0; n < 300 && !duel.Ended; n++)
            {
                duel.Process();
                Assert.IsEmpty(errors, setup + "\n" + string.Join("\n", errors));
                for (int i = 0; i < duel.Length;)
                {
                    int len = OcgMsg.Length(duel.Buffer, i);
                    Assert.Greater(len, 0);
                    if (duel.Buffer[i] == OcgMsg.Win)
                    {
                        Assert.AreEqual(0,duel.Buffer[i+1]);
                        Assert.AreEqual(win,duel.Buffer[i+2]);
                        return null;
                    }
                    if (duel.Buffer[i] == OcgMsg.StageNotify)
                    {
                        string key = OcgStage.ReadNotify(duel.Buffer, i, out _, args);
                        if (key.StartsWith("duel:"))
                        {
                            EraEventChecks.AssertDuelNotifyMatchesComPolarity(key, args[0], args.Count > 4 ? args[4] : 0);
                            if (key == notice)
                            {
                                matches++;
                                Assert.AreEqual(target == 0 ? 0 : 1, args[2]);
                                if (target != 0) Assert.AreEqual(target, args[4], "selected body");
                                Assert.AreEqual(intensity, args[1]);
                            }
                        }
                    }
                    else if (OcgPrompt.IsPrompt(duel.Buffer[i]))
                    {
                        p.Parse(duel.Buffer, i);
                        if (p.Kind == OcgPromptKind.IdleCommand)
                        {
                            if (done)
                            {
                                Assert.AreEqual(0, win, "Expected an alternate victory");
                                if (verify != null)
                                {
                                    OcgLibrary.SetVirtualScript(script, verify);
                                    Assert.IsTrue(duel.LoadScript(script), string.Join("\n", errors));
                                }
                                var board = new OcgBoard();
                                board.Read(duel, true);
                                Assert.IsEmpty(errors, string.Join("\n", errors));
                                if (notice != null) Assert.AreEqual(1, matches, notice);
                                return board.Players;
                            }
                            if (end) duel.Respond(p.EndPhase());
                            else
                            {
                                int k = p.Activatable.FindIndex(a => a.Card.Code == action);
                                Assert.GreaterOrEqual(k, 0, setup + " action " + action);
                                duel.Respond(p.Activate(k));
                            }
                            done = true;
                        }
                        else if (p.Kind == OcgPromptKind.SelectChain && done && trigger != 0 &&
                                 p.Activatable.Exists(a => a.Card.Code == trigger))
                            duel.Respond(p.Chain(p.Activatable.FindIndex(a => a.Card.Code == trigger)));
                        else if (p.Kind == OcgPromptKind.EffectYesNo && p.Card.Code != trigger)
                            duel.Respond(p.No());
                        else if (p.Kind == OcgPromptKind.Option) duel.Respond(p.Choose(monster ? 1 : 0));
                        else if (p.Kind == OcgPromptKind.YesNo) duel.Respond(p.Yes());
                        else duel.Respond(OcgSimpleBot.Choose(p, 0, 0, null));
                    }
                    i += len;
                }
            }
            Assert.Fail("No final idle command for " + setup);
            return null;
        }
        finally
        {
            OcgLibrary.RemoveVirtualScript(script);
            OcgLibrary.ScriptError -= Capture;
        }
    }

    [Test] public static void QueenDeploysFromHand()
    {
        var p = Play("st(79640) h(39607)",39607);
        Assert.IsTrue(p[0].MZone.Any(c => c?.Code == 39607));
    }

    [Test] public static void FitterPlacesFromDeck()
    {
        var p = Play("h(39608) d(79641)",39608,notice:"duel:79641:milker",intensity:1);
        Assert.IsTrue(p[0].SZone.Any(c => c?.Code == 79641));
        Assert.AreEqual(39608u,p[0].Grave.Single().Code);
    }

    [Test] public static void TrainerAnimatesAndSearches()
    {
        var p = Play("m(39609) st(79644) d(39608)",39609);
        Assert.AreEqual(600,p[0].MZone[0].Attack);
        Assert.IsTrue(p[0].MZone.Any(c => c?.Code == 79644 && c.Attack == 0));
        Assert.AreEqual(39608u,p[0].Hand.Single().Code);
    }

    [Test] public static void MilkerCountsDistinctEquips()
    {
        var p = Play("m(39609) m(59680,0,1) st(79641) st(79643,1) st(79643,2)",0);
        Assert.AreEqual(1800,p[0].MZone[0].Defense);
        Assert.AreEqual(600,p[1].MZone[0].Attack);
        Assert.AreEqual(1200,p[1].MZone[0].Defense);
    }

    [Test] public static void FiveDistinctNamesEnableVictory()
    {
        Play("st(79640) st(79641,1) st(79642,2) st(79643,3) st(79644,4)",79640,win:0x41);
    }

    [Test] public static void PlayerEquipment79640()
    {
        var p = Play("h(79640)",79640,notice:"duel:79640:gag",intensity:1);
        Assert.IsTrue(p[0].SZone.Any(c => c?.Code == 79640));
    }

    [Test] public static void PlayerEquipment79641()
    {
        var p = Play("h(79641)",79641,notice:"duel:79641:milker",intensity:1);
        Assert.IsTrue(p[0].SZone.Any(c => c?.Code == 79641));
    }

    [Test] public static void PlayerEquipment79642()
    {
        var p = Play("h(79642)",79642,notice:"duel:79642:clit_sucker",intensity:1);
        Assert.IsTrue(p[0].SZone.Any(c => c?.Code == 79642));
    }

    [Test] public static void PlayerEquipment79643()
    {
        var p = Play("h(79643)",79643,notice:"duel:79643:vibrator",intensity:1);
        Assert.IsTrue(p[0].SZone.Any(c => c?.Code == 79643));
    }

    [Test] public static void PlayerEquipment79644()
    {
        var p = Play("h(79644)",79644,notice:"duel:79644:anal_plug",intensity:1);
        Assert.IsTrue(p[0].SZone.Any(c => c?.Code == 79644));
    }

    internal static void Playout(string module)
    {
        var mod = Init();
        var deck = JObject.Parse(File.ReadAllText(Path.Combine(mod,"Presets","Decks","ERAOCG",module+".json")));
        uint[] Expand(string zone) => deck[zone].SelectMany(c => Enumerable.Repeat((uint)c["id"], (int)c["copies"])).ToArray();
        var main = Expand("main");
        var extra = Expand("extra");
        EraCatalogChecks.CheckMainDeck(main.Length, module);
        var all = main.Concat(extra).Distinct().ToArray();
        foreach (uint code in all) Assert.IsTrue(OcgDuelHost.Supports(code), code.ToString());
        var errors = new List<string>();
        void Capture(IntPtr handle,string text) => errors.Add(text);
        OcgLibrary.ScriptError += Capture;
        try
        {
            using var host = new OcgDuelHost(79640,new[] {main,main.ToArray()},new[] {extra,extra.ToArray()},
                0,true,true,genders:OcgDuelHost.GenderTable(all,null));
            host.Level[0] = host.Level[1] = OcgBotLevel.Simple;
            for (int i=0; i<4000 && !host.Finished; i++) host.Step();
            Assert.IsEmpty(errors,string.Join("\n",errors));
            Assert.IsNull(host.Error);
            Assert.IsTrue(host.Finished);
        }
        finally { OcgLibrary.ScriptError -= Capture; }
    }

    [Test] public static void ToyPreset() => Playout("EraSealedToys");
}

public static class OcgSugarRushChecks
{
    [Test] public static void SugarPreset() => OcgSealedToysChecks.Playout("EraSugarRush");

    [Test] public static void PusherSearchesAtThreshold()
    {
        var p = OcgSealedToysChecks.Play("h(79686) d(79682) d(79685) Debug.SetPlayerInfo(1,20000,0,0)",79686);
        CollectionAssert.AreEquivalent(new uint[]{79682,79685},p[0].Hand.Select(c=>c.Code));
    }

    [Test] public static void ParadiseUsesAllPlayerCounters()
    {
        var p = OcgSealedToysChecks.Play("h(79685) Era.Sugar.change(1,4)",79685);
        Assert.AreEqual(10000,p[1].LP);
        OcgSealedToysChecks.Play("h(79685) Era.Sugar.change(1,44)",79685,win:0x40);
    }

    [Test] public static void FriendReplacesDestruction()
    {
        const string setup = @"h(79681) m(39607,0,1) Era.Sugar.change(1,1)
local e=Effect.GlobalEffect()
e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
e:SetCode(EVENT_CHAIN_END)
e:SetOperation(function(e)
  e:Reset()
  local g=Duel.GetMatchingGroup(Era.Sugar.friend,0,LOCATION_MZONE,0,nil)
  assert(g:GetCount()==2)
  Duel.Destroy(g:GetFirst(),REASON_EFFECT)
end)
Duel.RegisterEffect(e,0)";
        var p=OcgSealedToysChecks.Play(setup,79681,monster:true,verify:"assert(Era.Sugar.player(1)==0)");
        Assert.AreEqual(2,p[0].MZone.Count(c=>c?.Code==179680));
    }

    [Test] public static void TruckStaysInFieldZone()
    {
        var p = OcgSealedToysChecks.Play("h(79684)",79684);
        Assert.AreEqual(79684u,p[0].SZone[5].Code);
    }

    [Test] public static void TruckRecyclesTwoOnActivation()
    {
        var p = OcgSealedToysChecks.Play("st(79684,5) h(79680) g(99681) g(99682) d(39607)",79680,79684);
        Assert.AreEqual(1,p[0].HandCount);
        Assert.AreEqual(1,p[0].GraveCount);
        Assert.AreEqual(2,p[0].DeckCount);
    }

    [Test] public static void CastellaSummonsTwoFriendsWithLiveDefense()
    {
        var p = OcgSealedToysChecks.Play("h(79681) m(39607,0,1) Era.Sugar.change(1,2)",79681,monster:true,
            notice:"duel:79681:sugar_drug",target:39607,intensity:1);
        Assert.AreEqual(8300,p[1].LP);
        Assert.AreEqual(2,p[0].MZone.Count(c=>c?.Code == 179680 && c.Defense == 600));
    }

    [Test] public static void PlayerBranch79680()
    {
        var p = OcgSealedToysChecks.Play("h(79680) d(79685) d(79685) d(79685) g(79680) st(79684,5,1)",79680,
            verify:"assert(Era.Sugar.player(1)==1)");
        Assert.AreEqual(8100,p[1].LP);
    }

    [Test] public static void PlayerBranch79681()
    {
        var p = OcgSealedToysChecks.Play("h(79681) d(79685) d(79685) d(79685) g(79680) st(79684,5,1)",79681,
            verify:"assert(Era.Sugar.player(1)==1)");
        Assert.AreEqual(8100,p[1].LP);
    }

    [Test] public static void PlayerBranch79682()
    {
        var p = OcgSealedToysChecks.Play("h(79682) d(79685) d(79685) d(79685) g(79680) st(79684,5,1)",79682,
            verify:"assert(Era.Sugar.player(1)==1)");
        Assert.AreEqual(8100,p[1].LP);
    }

    [Test] public static void PlayerBranch99680()
    {
        var p = OcgSealedToysChecks.Play("Debug.AddCard(99680,0,0,LOCATION_SZONE,0,POS_FACEDOWN) d(79685) d(79685) d(79685) g(79680) st(79684,5,1)",99680,
            verify:"assert(Era.Sugar.player(1)==1)");
        Assert.AreEqual(8100,p[1].LP);
    }

    [Test] public static void PlayerBranch99681()
    {
        var p = OcgSealedToysChecks.Play("Debug.AddCard(99681,0,0,LOCATION_SZONE,0,POS_FACEDOWN) d(79685) d(79685) d(79685) g(79680) st(79684,5,1)",99681,
            verify:"assert(Era.Sugar.player(1)==1)");
        Assert.AreEqual(8100,p[1].LP);
    }

    [Test] public static void PlayerBranch99682()
    {
        var p = OcgSealedToysChecks.Play("Debug.AddCard(99682,0,0,LOCATION_SZONE,0,POS_FACEDOWN) d(79685) d(79685) d(79685) g(79680) st(79684,5,1)",99682,
            verify:"assert(Era.Sugar.player(1)==1)");
        Assert.AreEqual(8100,p[1].LP);
    }

    [Test] public static void ChefAddsCounterInResponse()
    {
        OcgSealedToysChecks.Play("m(59680) h(79680)",79680,59680,verify:"assert(Era.Sugar.player(1)==2)");
    }

    [Test] public static void BartenderAddsOverlayAndHeals()
    {
        var p=OcgSealedToysChecks.Play("m(59681) h(79680)",79680,59681,
            verify:"assert(Duel.GetFieldCard(0,LOCATION_MZONE,0):GetOverlayCount()==1)");
        Assert.AreEqual(8500,p[0].LP);
        Assert.AreEqual(8600,p[1].LP);
    }

    [Test] public static void PharmacistCyclesTwoCards()
    {
        var p=OcgSealedToysChecks.Play("m(59682) h(79680) d(79685) d(79685)",79680,59682);
        Assert.AreEqual(2,p[0].Grave.Count(c=>c.Code==79685));
    }
}
