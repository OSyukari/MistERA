using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using NUnit.Framework;

public static class OcgNegastarSupportChecks
{
    const string Setup = @"
EraGenderTable={[46986414]=1,[59560]=1}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function m(id,i,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_MZONE,i or 0,POS_FACEUP_ATTACK,true) end
local function h(id) return Debug.AddCard(id,0,0,LOCATION_HAND,0,POS_FACEUP) end
local function g(id) return Debug.AddCard(id,0,0,LOCATION_GRAVE,0,POS_FACEUP,true) end
local function x(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_EXTRA,0,POS_FACEDOWN) end
local function d(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_DECK,0,POS_FACEDOWN) end
";
    const string Revive = @"
local tc=g(59560)
local source=m(89631139)
local e=Effect.CreateEffect(source)
e:SetType(EFFECT_TYPE_IGNITION)
e:SetRange(LOCATION_MZONE)
e:SetOperation(function() Duel.SpecialSummon(tc,0,0,0,false,false,POS_FACEUP_ATTACK) end)
source:RegisterEffect(e)
";

    static OcgPlayerBoard[] Play(string setup, uint[] actions, string notices = "", string verify = null,
        int sensitivity = 0, bool attack = false, bool synchro = false, uint blocked = 0, int? expectedFrame = null)
    {
        string root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        OcgLibrary.InitializeDefault(Path.Combine(root, "Data"));
        string catalog = Path.Combine(root, "Mods", "OcgScriptsEra", "Cards", "ERAOCG_nsfw");
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(catalog, "EraCrossSupport.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(catalog, "EraSlime.json")));
        const string script = "negastar_support_check.lua";
        var errors = new List<string>();
        var events = new List<string>();
        var args = new List<int>();
        void Capture(IntPtr handle, string text) => errors.Add(text);
        OcgLibrary.ScriptError += Capture;
        OcgLibrary.SetVirtualScript(script, Setup + setup + "\nDebug.ReloadFieldEnd()");
        try
        {
            using var duel = OcgDuel.Create(59560);
            duel.EraSource = (key, player, code) =>
                key == "sensitivity_a" && player == 0 && code == 46986414 ? sensitivity : 0;
            Assert.IsTrue(duel.LoadScript(script), string.Join("\n", errors));
            duel.Start();
            var p = new OcgPrompt();
            int action = 0;
            bool attacked = false;
            for (int n = 0; n < 200 && !duel.Ended; n++)
            {
                duel.Process();
                Assert.IsEmpty(errors, string.Join("\n", errors));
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
                            events.Add(key);
                            Assert.AreEqual(300, args[1]);
                            Assert.AreEqual(1, args[2]);
                            Assert.AreEqual(args[0], args[4]);
                            Assert.AreEqual(key.EndsWith("seedbed_copy") ? 1 : 0, args[3]);
                            if (expectedFrame.HasValue)
                                Assert.AreEqual(expectedFrame.Value, args.Count > 5 ? args[5] : 0, key + " frame");
                        }
                    }
                    else if (OcgPrompt.IsPrompt(duel.Buffer[i]))
                    {
                        p.Parse(duel.Buffer, i);
                        if (p.Kind == OcgPromptKind.IdleCommand && action < actions.Length)
                        {
                            uint id = actions[action++];
                            int k = synchro ? p.SpSummonable.FindIndex(a => a.Code == id)
                                : p.Activatable.FindIndex(a => a.Card.Code == id);
                            Assert.GreaterOrEqual(k, 0, setup + ", action " + action);
                            duel.Respond(synchro ? p.SpSummon(k) : p.Activate(k));
                        }
                        else if (p.Kind == OcgPromptKind.IdleCommand && attack)
                            duel.Respond(p.BattlePhase());
                        else if (p.Kind == OcgPromptKind.BattleCommand && !attacked)
                        {
                            Assert.IsTrue(p.Attackers.Single().DirectAttack);
                            attacked = true;
                            duel.Respond(p.Attack(0));
                        }
                        else if (p.Kind == OcgPromptKind.IdleCommand || p.Kind == OcgPromptKind.BattleCommand)
                        {
                            if (blocked != 0) Assert.IsFalse(p.Activatable.Any(a => a.Card.Code == blocked));
                            if (verify != null)
                            {
                                OcgLibrary.SetVirtualScript(script, verify);
                                Assert.IsTrue(duel.LoadScript(script), string.Join("\n", errors));
                            }
                            Assert.AreEqual(notices, string.Join(",", events));
                            var board = new OcgBoard();
                            board.Read(duel, true);
                            Assert.IsEmpty(errors, string.Join("\n", errors));
                            return board.Players;
                        }
                        else if (p.Kind == OcgPromptKind.SelectChain && p.Activatable.Any(a => a.Card.Code == 59560))
                            duel.Respond(p.Chain(p.Activatable.FindIndex(a => a.Card.Code == 59560)));
                        else if (p.Kind == OcgPromptKind.EffectYesNo || p.Kind == OcgPromptKind.YesNo)
                            duel.Respond(p.Yes());
                        else duel.Respond(OcgSimpleBot.Choose(p, 0, 0, null));
                    }
                    i += len;
                }
            }
            Assert.Fail("No final command for " + setup);
            return null;
        }
        finally
        {
            OcgLibrary.RemoveVirtualScript(script);
            OcgLibrary.ScriptError -= Capture;
        }
    }

    [Test] public static void TailEquipsAndLocksMaterials()
    {
        Play("m(46986414) h(39550)", new uint[] {39550}, "duel:39550:tail_fit",
            "assert(not Duel.GetFieldCard(0,LOCATION_MZONE,0):IsCanBeFusionMaterial())", expectedFrame:0);
    }

    [Test] public static void TailLocksBelowSensitivityThree()
    {
        Play("m(46986414) h(39550)", new uint[] {39550}, "duel:39550:tail_fit",
            "assert(not Duel.GetFieldCard(0,LOCATION_MZONE,0):IsCanBeFusionMaterial())", sensitivity:2, expectedFrame:0);
    }

    [Test] public static void TailExemptsSensitivityThreeOrHigher()
    {
        foreach (int level in new[] { 3, 4 })
        Play("m(46986414) h(39550)", new uint[] {39550}, "duel:39550:tail_fit",
            "assert(Duel.GetFieldCard(0,LOCATION_MZONE,0):IsCanBeFusionMaterial())", sensitivity:level, expectedFrame:2);
    }

    [Test] public static void TailExemptsGusto()
    {
        Play(@"local tc=m(46986414) h(39550)
local e=Effect.CreateEffect(tc)
e:SetType(EFFECT_TYPE_SINGLE)
e:SetCode(EFFECT_ADD_SETCODE)
e:SetValue(SET_GUSTO)
tc:RegisterEffect(e)", new uint[] {39550}, "duel:39550:tail_fit",
            "assert(Duel.GetFieldCard(0,LOCATION_MZONE,0):IsCanBeFusionMaterial())", expectedFrame:2);
    }

    [Test] public static void TailRevivesThenReleasesAndCopiesLevel()
    {
        var p = Play("g(46986414) g(39550)", new uint[] {39550,39550},
            "duel:39550:tail_fit,duel:39550:tail_release")[0];
        Assert.AreEqual(0, p.MZone.Single(c => c?.Code == 46986414).Attack);
        Assert.AreEqual(7, p.MZone.Single(c => c?.Code == 39550).Level);
    }

    [Test] public static void TailUniqueAcrossBothFields()
    {
        Play("m(39550,0,1) m(46986414) h(39550)", Array.Empty<uint>(), blocked:39550);
    }

    [Test] public static void PrincessSynchrosUsingTailAndFemale()
    {
        var p = Play("m(39550) m(46986414,1) x(59560)", new uint[] {59560}, synchro:true)[0];
        Assert.AreEqual(59560u, p.MZone.Single(c => c != null).Code);
    }

    [Test] public static void PrincessTributesThenReturnsHandCard()
    {
        var p = Play("m(59560) d(89631139) d(46986414)", new uint[] {59560})[0];
        Assert.AreEqual(59560u, p.Grave.Single().Code);
        Assert.AreEqual(0, p.HandCount);
        Assert.AreEqual(2, p.DeckCount);
    }

    [Test] public static void PrincessRequiresGenderlessMonsterToTribute()
    {
        Play("m(59560) d(46986414)", Array.Empty<uint>(), blocked:59560);
    }

    [Test] public static void PrincessAwardsBothExperienceRangesIndependently()
    {
        var previous = UnityEngine.Random.state;
        try
        {
            UnityEngine.Random.InitState(59560);
            var pairs = new HashSet<(int, int)>();
            for (int i = 0; i < 128; i++) pairs.Add(EraDuelEvents.SeedbedExperience());
            CollectionAssert.AreEquivalent(new[] { (1,1), (1,2), (1,3), (2,1), (2,2), (2,3) }, pairs);
        }
        finally { UnityEngine.Random.state = previous; }
    }

    [Test] public static void PrincessRevivedBanishesAndCopiesIdentity()
    {
        var p = Play(Revive + "d(46986414,1)", new uint[] {89631139}, "duel:59560:seedbed_copy", @"
local tc=Duel.GetFirstMatchingCard(Card.IsType,1,LOCATION_MZONE,0,nil,TYPE_TOKEN)
assert(Era.IsSeedbed(tc) and Era.IsFemale(tc) and Era.OriginOwner(tc)==1 and Era.OriginCode(tc)==46986414)
assert(tc:IsCode(46986414) and tc:IsDefensePos() and not tc:IsCanBeFusionMaterial())")[1];
        Assert.AreEqual(46986414u, p.Removed.Single().Code);
        Assert.AreEqual(50, p.MZone.Single(c => c != null).Attack);
    }

    [Test] public static void PrincessHalvesOnlyDuringDirectAttack()
    {
        var b = Play("m(46986414) m(59560,0,1)", Array.Empty<uint>(), attack:true);
        Assert.AreEqual(6750, b[1].LP);
        Assert.AreEqual(2500, b[0].MZone[0].Attack);
    }

    [Test] public static void PrincessCanCopyAnExtraDeckMonster()
    {
        var p = Play(Revive + "EraGenderTable[59750]=1 x(59750,1)", new uint[] {89631139},
            "duel:59560:seedbed_copy", @"
local tc=Duel.GetFirstMatchingCard(Card.IsType,1,LOCATION_MZONE,0,nil,TYPE_TOKEN)
assert(tc:IsCode(59750) and tc:GetOriginalCode()==159560 and tc:GetLevel()==1)
assert(tc:IsRace(RACE_FIEND) and tc:IsAttribute(ATTRIBUTE_DARK) and tc:IsType(TYPE_NORMAL))
assert(Era.IsSeedbed(tc) and Era.OriginCode(tc)==59750 and Era.OriginOwner(tc)==1)")[1];
        Assert.AreEqual(59750u, p.Removed.Single().Code);
        Assert.AreEqual(0, p.ExtraCount);
    }

    [Test] public static void PrincessBanishesNamesakeButCannotCreateDuplicate()
    {
        var p = Play(Revive + "x(59560,1)", new uint[] {89631139}, "duel:59560:seedbed_copy")[1];
        Assert.AreEqual(59560u, p.Removed.Single().Code);
        Assert.IsFalse(p.MZone.Any(c => c != null));
    }
}
