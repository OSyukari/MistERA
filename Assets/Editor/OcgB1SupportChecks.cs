using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using NUnit.Framework;

public static class OcgB1SupportChecks
{
    // Stand-ins for missing series members are scoped to the current duel.
    const string Setup = @"
EraGenderTable={[46986414]=1,[59540]=1}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function m(id,i,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_MZONE,i or 0,POS_FACEUP_ATTACK,true) end
local function h(id) return Debug.AddCard(id,0,0,LOCATION_HAND,0,POS_FACEUP) end
local function g(id) return Debug.AddCard(id,0,0,LOCATION_GRAVE,0,POS_FACEUP,true) end
local function x(id) return Debug.AddCard(id,0,0,LOCATION_EXTRA,0,POS_FACEDOWN) end
local function change(tc,code,value)
    local a=Effect.CreateEffect(tc)
    a:SetType(EFFECT_TYPE_SINGLE)
    a:SetCode(code)
    a:SetValue(value)
    tc:RegisterEffect(a)
end
local function main(op)
    local e=Effect.GlobalEffect()
    e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
    e:SetCode(EVENT_PHASE_START+PHASE_MAIN1)
    e:SetOperation(op)
    Duel.RegisterEffect(e,0)
end
";
    static OcgPlayerBoard[] Play(string setup, uint activate = 0, bool contact = false, bool attack = false,
        int reaction = 0, string verify = null, bool roll = false)
    {
        string root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        OcgLibrary.InitializeDefault(Path.Combine(root, "Data"));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(root, "Mods", "OcgScriptsEra",
            "Cards", "ERAOCG_nsfw", "EraCrossSupport.json")));
        const string script = "b1_support.lua";
        var errors = new List<string>();
        void Capture(IntPtr handle, string text) => errors.Add(text);
        OcgLibrary.ScriptError += Capture;
        OcgLibrary.SetVirtualScript(script, Setup + setup);
        try
        {
            using var duel = OcgDuel.Create(31056);
            Assert.IsTrue(duel.LoadScript(script), string.Join("\n", errors));
            duel.Start();
            var p = new OcgPrompt();
            var args = new List<int>();
            int notices = 0, die = 0;
            bool attacked = false;
            for (int n = 0; n < 240 && !duel.Ended; n++)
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
                            Assert.AreEqual("duel:39682:tentacle_caress", key);
                            Assert.AreEqual(1, args[2]);
                            Assert.AreEqual(46986414, args[4]);
                            Assert.AreEqual(reaction, args[1]);
                            notices++;
                        }
                    }
                    else if (duel.Buffer[i] == OcgMsg.TossDice) die = duel.Buffer[i + 3];
                    else if (OcgPrompt.IsPrompt(duel.Buffer[i]))
                    {
                        p.Parse(duel.Buffer, i);
                        if (p.Kind == OcgPromptKind.IdleCommand)
                        {
                            if (contact)
                            {
                                int k = p.SpSummonable.FindIndex(c => c.Code == 59540);
                                Assert.GreaterOrEqual(k, 0, "contact procedure");
                                duel.Respond(p.SpSummon(k));
                                contact = false;
                            }
                            else if (activate != 0)
                            {
                                int k = p.Activatable.FindIndex(a => a.Card.Code == activate);
                                Assert.GreaterOrEqual(k, 0, "activation " + activate);
                                duel.Respond(p.Activate(k));
                                activate = 0;
                            }
                            else if (attack && !attacked) duel.Respond(p.BattlePhase());
                            else
                            {
                                if (verify != null)
                                {
                                    OcgLibrary.SetVirtualScript(script, verify);
                                    Assert.IsTrue(duel.LoadScript(script), string.Join("\n", errors));
                                }
                                var board = new OcgBoard();
                                board.Read(duel, true);
                                Assert.IsEmpty(errors, string.Join("\n", errors));
                                Assert.AreEqual(reaction == 0 ? 0 : 1, notices);
                                if (roll)
                                {
                                    Assert.That(die, Is.InRange(1, 6));
                                    Assert.AreEqual(die <= 2 ? 8000 : 5000, board.Players[1].LP);
                                }
                                return board.Players;
                            }
                        }
                        else if (p.Kind == OcgPromptKind.BattleCommand)
                        {
                            duel.Respond(attacked ? p.Main2() : p.Attack(0));
                            attacked = true;
                        }
                        else if (p.Kind == OcgPromptKind.SelectChain && p.Activatable.Count > 0 && activate != 59540)
                            duel.Respond(p.Chain(0));
                        else if (p.Kind == OcgPromptKind.SelectCard && activate == 59540 && p.Max == 3)
                        {
                            Assert.AreEqual(4, p.Cards.Count);
                            int deck = p.Cards.FindIndex(a => a.Card.Location == OcgLocation.Deck);
                            Assert.GreaterOrEqual(deck, 0);
                            duel.Respond(p.Select(new[] {0, 1, Math.Max(2, deck)}));
                        }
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

    [Test] public static void EggShufflesItselfAndSummonsAnotherGraydle()
    {
        var board = Play(@"
local egg=h(31056)
local other=g(39682)
Debug.ReloadFieldEnd()
change(other,EFFECT_ADD_SETCODE,SET_GRAYDLE)
assert(egg:IsTuner(other) and egg:IsNotTuner(other))
", 31056)[0];
        Assert.AreEqual(0, board.Hand.Count);
        Assert.IsTrue(board.MZone.Any(c => c?.Code == 39682));
    }

    [Test] public static void EggBattleDestructionCanReturnItself()
    {
        var board = Play(@"
m(31056)
m(89631139,0,1)
Debug.ReloadFieldEnd()
", attack:true)[0];
        Assert.IsTrue(board.Hand.Any(c => c.Code == 31056));
    }

    [Test] public static void EggEffectDestructionCanReturnItself()
    {
        var board = Play(@"
local egg=m(31056)
Debug.ReloadFieldEnd()
local destroy=Effect.CreateEffect(egg)
destroy:SetType(EFFECT_TYPE_IGNITION)
destroy:SetRange(LOCATION_MZONE)
destroy:SetOperation(function() Duel.Destroy(egg,REASON_EFFECT) end)
egg:RegisterEffect(destroy)
", 31056)[0];
        Assert.IsTrue(board.Hand.Any(c => c.Code == 31056));
    }

    [Test] public static void QueenFusionCopiesFemaleMaterial()
    {
        Play(@"
queen=x(59540)
local female=m(46986414)
local parasite=m(31056,1)
Debug.ReloadFieldEnd()
main(function()
    local mg=Group.FromCards(female,parasite)
    assert(not queen:CheckFusionMaterial(mg,nil,0))
    change(parasite,EFFECT_ADD_SETCODE,SET_PARASITE)
    assert(queen:CheckFusionMaterial(mg,nil,0))
    queen:SetMaterial(mg)
    Duel.SendtoGrave(mg,REASON_MATERIAL+REASON_FUSION)
    Duel.SpecialSummon(queen,SUMMON_TYPE_FUSION,0,0,false,false,POS_FACEUP_ATTACK)
end)
", verify: "assert(queen:IsLocation(LOCATION_MZONE) and queen:IsCode(46986414) and Era.OriginOwner(queen)==0)");
    }

    [Test] public static void QueenTributesOpposingMaterialAndTransfersEquipWithControl()
    {
        var b = Play(@"
queen=x(59540)
local first=m(39682)
m(46986414,0,1)
victim=m(89631139,1,1)
local deck=Debug.AddCard(31056,0,0,LOCATION_DECK,0,POS_FACEDOWN)
local parasites={deck,g(31056),g(31056),g(31056)}
Debug.ReloadFieldEnd()
change(first,EFFECT_ADD_CODE,39601)
for _,tc in ipairs(parasites) do change(tc,EFFECT_ADD_SETCODE,SET_PARASITE) end
", 59540, contact:true, verify:@"
assert(queen:IsCode(46986414) and Era.OriginOwner(queen)==1)
assert(victim:IsControler(0) and victim:GetEquipCount()==1 and queen:GetEquipCount()==2)
");
        Assert.AreEqual(0, b[0].DeckCount);
        Assert.AreEqual(1, b[0].Grave.Count(c => c.Code == 31056));
        Assert.AreEqual(3000, b[0].MZone.Single(c => c?.Code == 59540).Attack);
        Assert.IsTrue(b[1].Grave.Any(c => c.Code == 46986414));
    }

    [Test] public static void TentacleEquipsAndReactsToRealWearer()
    {
        var b = Play("m(39682) m(46986414,0,1) Debug.ReloadFieldEnd()", attack:true, reaction:100);
        Assert.IsTrue(b[0].SZone.Any(c => c?.Code == 39682 && c.HasEquipTarget));
        Play("m(39682) local tc=m(46986414,0,1) Debug.ReloadFieldEnd() change(tc,EFFECT_CHANGE_RACE,RACE_MACHINE)",
            attack:true, reaction:200);
    }

    [Test] public static void TentacleAuraStacksAcrossZonesAndChecksBothSides()
    {
        var b = Play(@"
m(39682)
m(46986414,0,1)
Debug.AddCard(39682,0,0,LOCATION_SZONE,0,POS_FACEUP,true)
Debug.ReloadFieldEnd()
");
        Assert.AreEqual(400, b[0].MZone[0].Attack);
        Assert.AreEqual(1500, b[1].MZone[0].Defense);
    }

    [Test] public static void TentacleRollControlsAttackNegation()
    {
        Play(@"
m(89631139)
Debug.AddCard(39682,1,1,LOCATION_SZONE,0,POS_FACEUP,true)
Debug.ReloadFieldEnd()
", attack:true, roll:true);
    }
}
