using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public static class OcgSlimeChecks
{
    const string Setup = @"
EraGenderTable={[39755]=1,[39756]=1,[39757]=1,[39758]=1,[39759]=1,[59750]=1,[59751]=1,[59752]=1,[59753]=1}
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
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(mod, "Cards", "ERAOCG_nsfw", "EraSlime.json")));
        return mod;
    }

    static OcgPlayerBoard[] Play(string setup, uint action, uint trigger = 0, bool summon = false,
        bool special = false, string notice = null, int target = 0, int intensity = 0, string verify = null,
        uint unavailable = 0, bool checkRecharge = false)
    {
        Init();
        string script = "slime_" + action + ".lua";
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
            int turns = 0;
            for (int n = 0; n < 300 && !duel.Ended; n++)
            {
                duel.Process();
                Assert.IsEmpty(errors, setup + "\n" + string.Join("\n", errors));
                for (int i = 0; i < duel.Length;)
                {
                    int len = OcgMsg.Length(duel.Buffer, i);
                    Assert.Greater(len, 0);
                    if (duel.Buffer[i] == OcgMsg.StageNotify)
                    {
                        string key = OcgStage.ReadNotify(duel.Buffer, i, out _, args);
                        if (key.StartsWith("duel:"))
                        {
                            EraEventChecks.AssertDuelNotifyMatchesComPolarity(key, args[0], args.Count > 4 ? args[4] : 0);
                            if (key == notice)
                            {
                                matches++;
                                Assert.AreEqual(1, args[2], "one physical participant");
                                Assert.AreEqual(target, args[4], "selected body");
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
                                if (checkRecharge)
                                {
                                    bool available = p.Activatable.Any(a => a.Card.Code == action);
                                    if (turns == 0) Assert.IsFalse(available, "Already used this turn");
                                    if (turns++ < 2)
                                    {
                                        duel.Respond(p.EndPhase());
                                        i += len;
                                        continue;
                                    }
                                    Assert.IsTrue(available, "Must recharge next turn");
                                }
                                if (unavailable != 0)
                                    Assert.IsFalse(p.Activatable.Any(a => a.Card.Code == unavailable),setup);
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
                            int k = summon ? p.Summonable.FindIndex(c => c.Code == action)
                                : special ? p.SpSummonable.FindIndex(c => c.Code == action)
                                : p.Activatable.FindIndex(a => a.Card.Code == action);
                            Assert.GreaterOrEqual(k, 0, setup + " action " + action);
                            done = true;
                            duel.Respond(summon ? p.Summon(k) : special ? p.SpSummon(k) : p.Activate(k));
                        }
                        else if (checkRecharge && p.Kind == OcgPromptKind.SelectCard && p.Min == 1 &&
                                 p.Cards.Exists(a => a.Card.Code == 39750))
                            duel.Respond(p.Select(new[] { p.Cards.FindIndex(a => a.Card.Code == 39750) }));
                        else if (p.Kind == OcgPromptKind.SelectChain && done && trigger != 0 &&
                                 p.Activatable.Exists(a => a.Card.Code == trigger))
                            duel.Respond(p.Chain(p.Activatable.FindIndex(a => a.Card.Code == trigger)));
                        else if (p.Kind == OcgPromptKind.EffectYesNo && p.Card.Code != trigger)
                            duel.Respond(p.No());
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

    [Test] public static void EggSendsBothHandCards()
    {
        var b = Play("h(39750) h(99751) d(39752)", 39750)[0];
        CollectionAssert.AreEquivalent(new uint[] {39750,99751}, b.Grave.Select(c => c.Code));
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 39752));
    }
    [Test] public static void EggRecoveryUsesTheOpposingSeedbed()
    {
        var b = Play("g(39750) m(39757,0,1)",39750,notice:"duel:39750:slime_birth",target:39757,intensity:100);
        Assert.IsTrue(b[0].Hand.Any(c => c.Code == 39750));
        Assert.AreEqual(39757,b[1].MZone[0].Code);
    }
    [Test] public static void SplitTakesDamageAfterSummon()
    {
        var b = Play("m(39752) g(39751)",39752)[0];
        Assert.AreEqual(7200,b.LP);
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 39751));
    }
    [Test] public static void TentacleSearchesGrave()
    {
        var b = Play("h(39753) g(79751)",39753,39753,summon:true)[0];
        Assert.IsTrue(b.Hand.Any(c => c.Code == 79751));
    }
    [Test] public static void ParasiteReturnsAsCostAndSearches()
    {
        var b = Play("g(39754) d(39750)",39754)[0];
        Assert.IsTrue(b.Deck.Any(c => c.Code == 39754));
        Assert.IsTrue(b.Hand.Any(c => c.Code == 39750));
    }
    [Test] public static void KosmochlorCanSummonFromGrave()
    {
        var b = Play("g(39755) st(79750,0,1)",39755,special:true)[0];
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 39755));
    }
    [Test] public static void AegirineMillsWaterAndRecruits()
    {
        var b = Play("h(39756) d(39750) d(39750)",39756,39756,special:true,
            notice:"duel:39756:slime_seedbed",target:39756,intensity:100)[0];
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 39750));
        Assert.IsTrue(b.SZone.Any(c => c?.Code == 39756));
        Assert.IsTrue(b.Grave.Any(c => c.Code == 39750));
    }
    [Test] public static void ActiCanSearchSpells()
    {
        var b = Play("h(39757) d(79750)",39757,39757,summon:true,
            notice:"duel:39757:slime_seedbed",target:39757,intensity:100)[0];
        Assert.IsTrue(b.Hand.Any(c => c.Code == 79750));
        Assert.IsTrue(b.SZone.Any(c => c?.Code == 39757));
    }
    [Test] public static void TinolaRevivesAnotherSlime()
    {
        var b = Play("m(39758) g(39750)",39758)[0];
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 39750));
        Assert.IsTrue(b.SZone.Any(c => c?.Code == 39758));
    }
    [Test] public static void TremoraUsesThePlacedCardAsMaterial()
    {
        var b = Play("h(39759) h(39750) x(59750)",39759)[0];
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 59750));
        Assert.AreEqual(2,b.GraveCount);
    }
    [Test] public static void NestPlacesOnOwnersSideAndDraws()
    {
        var b = Play("st(79750) g(39757,1) d(39750)",79750,
            notice:"duel:79750:slime_seedbed",target:39757,intensity:300);
        Assert.IsTrue(b[1].SZone.Any(c => c?.Code == 39757));
        Assert.IsTrue(b[0].Hand.Any(c => c.Code == 39750));
    }
    [Test] public static void SpringRecyclesThreeAndSendsNonSeedbed()
    {
        var b = Play("st(99750) g(39750) g(39751) g(39752) m(39753,0,1) m(39755,1,1)",99750);
        Assert.AreEqual(3,b[0].DeckCount);
        Assert.IsTrue(b[1].Grave.Any(c => c.Code == 39753));
        Assert.AreEqual(39755,b[1].MZone[1].Code);
    }
    [Test] public static void GoddessCountsBothFields()
    {
        var b = Play("m(59753) m(39757,1) m(39758,0,1) m(39759,1,1)",0)[0];
        Assert.AreEqual(4100,b.MZone[0].Attack);
        Assert.AreEqual(1900,b.MZone[1].Attack);
    }

    [Test] public static void CoreMakesGirlAndCapturesSecondMaterial()
    {
        var b = Play("h(39751) h(39757) x(59750)",39751,39751,
            notice:"duel:39751:slime_seedbed",target:39757,intensity:200,verify:@"
local c=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_MZONE,0,nil,59750)
assert(c and c:IsCode(39757) and Era.OriginCode(c)==39757 and c:IsSetCard(SET_SLIME))")[0];
        Assert.IsTrue(b.SZone.Any(c => c?.Code == 39757));
        Assert.AreEqual(2300,b.MZone.Single(c => c?.Code == 59750).Attack);
    }
    [Test] public static void GirlCountsEachMonsterOnlyOnceAndCapsBonus()
    {
        Assert.AreEqual(2300,Play("m(59750) g(39757) g(79750)",0)[0].MZone[0].Attack);
        Assert.AreEqual(3500,Play("m(59750) for i=1,6 do g(39750) end",0)[0].MZone[0].Attack);
    }
    [Test] public static void PrincessSendsNonSeedbedBeforePlacingTheFemale()
    {
        var b = Play("m(59751) m(39750,0,1) m(39757,1,1)",59751,
            notice:"duel:59751:slime_seedbed",target:39757,intensity:500);
        Assert.IsTrue(b[1].Grave.Any(c => c.Code == 39750));
        Assert.IsTrue(b[1].SZone.Any(c => c?.Code == 39757));
    }
    [Test] public static void QueenProtectsOnlyAttackPositionSlimes()
    {
        Play("m(59752) m(39750,1) Debug.AddCard(39751,0,0,LOCATION_MZONE,2,POS_FACEUP_DEFENSE,true)",0,verify:@"
assert(Duel.GetFieldCard(0,LOCATION_MZONE,1):IsHasEffect(EFFECT_INDESTRUCTABLE_EFFECT))
assert(Duel.GetFieldCard(0,LOCATION_MZONE,1):IsHasEffect(EFFECT_INDESTRUCTABLE_BATTLE))
assert(not Duel.GetFieldCard(0,LOCATION_MZONE,2):IsHasEffect(EFFECT_INDESTRUCTABLE_EFFECT))");
    }
    [Test] public static void RebirthSummonsStrictlyLowerFusion()
    {
        var b = Play("g(79751) g(59751) x(59750) x(59752)",79751)[0];
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 59750));
        CollectionAssert.AreEquivalent(new uint[] {59751,59752}, b.Extra.Select(c => c.Code));
        Assert.IsTrue(b.Deck.Any(c => c.Code == 79751));
    }
    [Test] public static void PitfallFromGraveReturnsAndReplacesDestruction()
    {
        var b = Play("h(39757) st(79750,0,1) g(99751,1) d(39750,1)",39757,99751,summon:true,
            notice:"duel:99751:slime_seedbed",target:39757,intensity:300);
        Assert.IsTrue(b[0].SZone.Any(c => c?.Code == 39757));
        Assert.IsTrue(b[1].Deck.Any(c => c.Code == 99751));
        Assert.IsTrue(b[1].MZone.Any(c => c?.Code == 39750));
    }

    [Test] public static void IcejadeFirstMaterialOverridesTheOtherFemale()
    {
        var b=Play("st(39756) g(39755,1) x(59751)",39756,verify:@"
local c=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_MZONE,0,nil,59751)
assert(c and c:IsCode(39756) and Era.OriginCode(c)==39756 and Era.OriginOwner(c)==0)");
        Assert.IsTrue(b[1].Deck.Any(c => c.Code == 39755));
        Assert.IsTrue(b[0].Deck.Any(c => c.Code == 39756));
    }
    [Test] public static void GirlCannotPayWithItsOnlyOtherMaterial()
    {
        Play("m(59750) m(39757,0,1) x(59751)",0,verify:@"
local c=Duel.GetFieldCard(0,LOCATION_MZONE,0)
assert(c:IsHasEffect(EFFECT_INDESTRUCTABLE_BATTLE) and c:GetAttack()==2000)",unavailable:59750);
    }
    [Test] public static void PitfallFromHandDestroysANonFemale()
    {
        var b=Play("h(39750) h(99751,1) st(79750,0,1)",39750,99751,summon:true);
        Assert.IsTrue(b[0].Grave.Any(c => c.Code == 39750));
        Assert.IsTrue(b[1].Grave.Any(c => c.Code == 99751));
    }

    [Test] public static void QueenReturnsNegatedSpellToDeck()
    {
        var b=Play("m(59752,0,1) st(39757,0,1) h(79750) d(39750)",79750,59752,
            notice:"duel:59752:slime_shield",target:39757,intensity:200);
        Assert.IsTrue(b[0].Deck.Any(c => c.Code == 79750));
        Assert.IsTrue(b[1].Grave.Any(c => c.Code == 39757));
    }
    [Test] public static void SplitUsesTopThreeWhenSentByEffect()
    {
        var b=Play("m(59751) m(39752,0,1) d(99751) d(79750) d(99750) d(39750) d(39757) d(39753)",59751,39752,
            notice:"duel:39752:slime_seedbed",target:39757,intensity:300);
        Assert.IsTrue(b[0].SZone.Any(c => c?.Code == 39757));
        CollectionAssert.AreEqual(new uint[] {99751,79750,99750,39750,39753},b[0].Deck.Select(c => c.Code));
    }
    [Test] public static void QueenPlacesOneFromEachZone()
    {
        var b=Play("m(59752) h(39755,1) d(39758,1)",59752);
        Assert.AreEqual(2,b[1].SZone.Count(c => c!=null));
    }
    [Test] public static void ParasiteSummonsOpposingSeedbed()
    {
        var b=Play("h(39754) st(39759,0,1)",39754,notice:"duel:39754:slime_seedbed",target:39759,intensity:300);
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code==39759));
    }
    [Test] public static void KosmochlorShufflesBothSidesMaterials()
    {
        var b=Play("st(39755) m(39750) st(39757,0,1) x(59752)",39755,verify:@"
local c=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_MZONE,0,nil,59752)
assert(c and c:IsCode(39755) and Era.OriginCode(c)==39755)");
        Assert.AreEqual(2,b[0].DeckCount);
        Assert.AreEqual(1,b[1].DeckCount);
    }
    [Test] public static void GoddessRevivalRechargesNextTurn()
    {
        var b=Play("m(59753) m(39757,1) m(39758,0,1) m(39759,1,1) m(39755,2,1) st(39757) " +
            "g(39750) g(39751) d(39752) d(39751,1)",59753,checkRecharge:true);
        Assert.AreEqual(1,b[0].Grave.Count(c => c.Code==39750 || c.Code==39751));
    }
    [Test] public static void PresetPlayout()
    {
        string mod = Init();
        var preset = JObject.Parse(File.ReadAllText(Path.Combine(mod,"Presets","Decks","ERAOCG","EraSlime.json")));
        uint[] Read(string key) => preset[key].SelectMany(x => Enumerable.Repeat((uint)x["id"],(int)x["copies"])).ToArray();
        var main = Read("main");
        var extra = Read("extra");
        EraCatalogChecks.CheckMainDeck(main.Length, "EraSlime");
        Assert.AreEqual(12,extra.Length);
        var ids = main.Concat(extra).Distinct().ToArray();
        Assert.AreEqual(18,ids.Length);
        foreach (uint id in ids) Assert.IsTrue(OcgDuelHost.Supports(id),id.ToString());
        var errors = new List<string>();
        void Capture(IntPtr handle, string text) => errors.Add(text);
        OcgLibrary.ScriptError += Capture;
        try
        {
            using var host = new OcgDuelHost(771,new[] { main, main },new[] { extra, extra },0,true,true,
                genders:OcgDuelHost.GenderTable(ids,null));
            host.Level[0] = host.Level[1] = OcgBotLevel.Simple;
            for (int i = 0; i < 2000 && !host.Finished; i++) host.Step();
            Assert.IsNull(host.Error,host.Error);
            Assert.IsEmpty(errors,string.Join("\n",errors));
            Assert.IsTrue(host.Finished);
        }
        finally { OcgLibrary.ScriptError -= Capture; }
    }
}
