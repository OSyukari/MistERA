using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using NUnit.Framework;

public static class OcgAnusphereTailChecks
{
    const string Setup = @"
EraGenderTable={[46986414]=1,[54455435]=1,[89631139]=1}
EraDuelistCode={[0]=89631139,[1]=46986414}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function add(code,zone,p,i)
    return Debug.AddCard(code,p or 0,p or 0,zone,i or 0,zone==LOCATION_DECK and POS_FACEDOWN or POS_FACEUP_ATTACK,true)
end
local function m(code,p) return add(code,LOCATION_MZONE,p) end
local function h(code) return add(code,LOCATION_HAND) end
local function trigger(tc,op)
    local e=Effect.CreateEffect(tc)
    e:SetType(EFFECT_TYPE_IGNITION)
    e:SetRange(LOCATION_MZONE)
    e:SetOperation(op)
    tc:RegisterEffect(e)
end
";

    static OcgPlayerBoard[] Play(string setup, uint[] actions, string expected = "", string verify = null,
        uint blocked = 0, Func<string, int, uint, int> source = null, bool defense = false)
    {
        string root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        OcgLibrary.InitializeDefault(Path.Combine(root, "Data"));
        foreach (string file in new[] { "EraAnusphere", "EraCrossSupport", "EraMindControl" })
            OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(root, "Mods", "OcgScriptsEra",
                "Cards", "ERAOCG_nsfw", file + ".json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(
            Path.Combine(root, "Mods", "OcgScripts", "Cards", "OCG", "Gusto.json")));
        const string name = "anusphere_tail_check.lua";
        var errors = new List<string>();
        var notices = new List<string>();
        var values = new List<int>();
        void Error(IntPtr _, string message) => errors.Add(message);
        OcgLibrary.ScriptError += Error;
        OcgLibrary.SetVirtualScript(name, Setup + setup + "\nDebug.ReloadFieldEnd()");
        try
        {
            using var duel = OcgDuel.Create(39551);
            duel.EraSource = source;
            Assert.IsTrue(duel.LoadScript(name), string.Join("\n", errors));
            duel.Start();
            var p = new OcgPrompt();
            int action = 0;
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
                        string key = OcgStage.ReadNotify(duel.Buffer, i, out _, values);
                        if (key.StartsWith("duel:", StringComparison.Ordinal))
                        {
                            EraEventChecks.AssertDuelNotifyMatchesComPolarity(key, values[0], values.Count > 4 ? values[4] : 0);
                            if (!key.StartsWith("duel:99550:", StringComparison.Ordinal))
                            {
                                Assert.AreEqual(1, values[2], key);
                                Assert.AreEqual(values[0], values[4], key);
                            }
                            notices.Add(key.Substring(5) + "=" + values[1]);
                        }
                    }
                    else if (OcgPrompt.IsPrompt(duel.Buffer[i]))
                    {
                        p.Parse(duel.Buffer, i);
                        if (p.Kind == OcgPromptKind.IdleCommand && action < actions.Length)
                        {
                            uint id = actions[action++];
                            int index = p.Activatable.FindIndex(a => a.Card.Code == id);
                            Assert.GreaterOrEqual(index, 0, $"Expected {id} at step {action} in {setup}");
                            duel.Respond(p.Activate(index));
                        }
                        else if (p.Kind == OcgPromptKind.IdleCommand)
                        {
                            if (blocked != 0) Assert.IsFalse(p.Activatable.Any(a => a.Card.Code == blocked));
                            if (verify != null)
                            {
                                OcgLibrary.SetVirtualScript(name, verify);
                                Assert.IsTrue(duel.LoadScript(name), string.Join("\n", errors));
                            }
                            Assert.AreEqual(expected, string.Join(",", notices));
                            var board = new OcgBoard();
                            board.Read(duel, true);
                            Assert.IsEmpty(errors, string.Join("\n", errors));
                            return board.Players;
                        }
                        else if (defense && p.Kind == OcgPromptKind.SelectPosition)
                        {
                            Assert.AreNotEqual(0, p.Mask & OcgPosition.FaceUpDefense);
                            duel.Respond(p.Position(OcgPosition.FaceUpDefense));
                        }
                        else if (p.Kind == OcgPromptKind.YesNo || p.Kind == OcgPromptKind.EffectYesNo)
                            duel.Respond(p.Yes());
                        else if (p.Kind == OcgPromptKind.SelectChain && !p.Activatable.Any(a => a.Forced))
                            duel.Respond(p.Pass());
                        else duel.Respond(OcgSimpleBot.Choose(p, 0, 0, null));
                    }
                    i += len;
                }
            }
            throw new AssertionException("No final prompt for " + setup);
        }
        finally
        {
            OcgLibrary.ScriptError -= Error;
            OcgLibrary.RemoveVirtualScript(name);
        }
    }

    [TestCase(39551), TestCase(39552), TestCase(39553)]
    public static void TailCannotDuplicateAcrossFields(int id)
    {
        Play($"m({id},1) m(46986414) h({id})", Array.Empty<uint>(), blocked:(uint)id);
    }

    [TestCase(39551, "LOCATION_HAND"), TestCase(39552, "LOCATION_DECK")]
    public static void TailFallbackCanSummonInFaceUpDefense(int id, string zone)
    {
        var p = Play($"h({id}) add(54455435,{zone})", new uint[] {(uint)id},
            $"{id}:tail_fit=300", defense:true);
        Assert.AreEqual(OcgPosition.FaceUpDefense, p[0].MZone.Single(tc => tc?.Code == 54455435).Position);
        Assert.IsTrue(p[0].SZone.Any(tc => tc?.Code == id));
    }

    [Test] public static void BigTailSummonsFromHandThenCallsWinda()
    {
        var p = Play("h(39551) h(46986414) add(54455435,LOCATION_DECK)", new uint[] {39551,39551},
            "39551:tail_fit=300,39551:tail_release=300")[0];
        CollectionAssert.AreEquivalent(new uint[] {46986414,39551,54455435},
            p.MZone.Where(c => c != null).Select(c => c.Code));
    }

    [TestCase(46986414, 7900), TestCase(54455435, 7800)]
    public static void BigTailReplacesOnlyFirstNonGustoActivation(int host, int lp)
    {
        var p = Play($"trigger(m({host}),function() Duel.Damage(1,100,REASON_EFFECT) end) h(39551)",
            new uint[] {39551,(uint)host,(uint)host},
            "39551:tail_fit=300" + (host == 54455435 ? "" : ",39551:tail_replace=300"));
        Assert.AreEqual(lp, p[1].LP);
    }

    [Test] public static void EvilTailSummonsFemalePsychicAndRecoversAnusphere()
    {
        var p = Play("h(39552) add(54455435,LOCATION_DECK) add(39551,LOCATION_GRAVE)",
            new uint[] {39552,39552}, "39552:tail_fit=300,39552:tail_release=300")[0];
        Assert.IsTrue(p.Grave.Any(tc => tc.Code == 54455435));
        Assert.AreEqual(39551u, p.Hand.Single().Code);
        Assert.AreEqual(39552u, p.MZone.Single(tc => tc != null).Code);
    }

    [Test] public static void EvilTailCannotCallNonPsychicFromDeck()
    {
        Play("h(39552) add(46986414,LOCATION_DECK)", Array.Empty<uint>(), blocked:39552);
    }

    [Test] public static void BitchTailRevivesToOpponentAndTakesOnRelease()
    {
        var p = Play("h(39553) add(46986414,LOCATION_GRAVE,1)", new uint[] {39553,39553},
            "39553:tail_fit=300,39553:tail_release=300,39553:tail_level=300",
            "assert(Duel.GetMatchingGroupCount(Card.IsSetCard,0,LOCATION_MZONE,0,nil,SET_BITCH)==1)");
        Assert.AreEqual(4, p[0].MZone.Single(tc => tc?.Code == 46986414).Level);
        Assert.IsFalse(p[1].MZone.Any(tc => tc != null));
    }

    [Test] public static void BitchTailTransfersWearerAndDrawsForFormerController()
    {
        var p = Play(@"trigger(m(46986414),function() Duel.Damage(1,100,REASON_EFFECT) end)
h(39553) add(89631139,LOCATION_DECK)", new uint[] {39553,46986414},
            "39553:tail_fit=300,39553:tail_replace=300");
        Assert.AreEqual(8000, p[1].LP);
        Assert.IsTrue(p[1].MZone.Any(tc => tc?.Code == 46986414));
        Assert.AreEqual(89631139u, p[0].Hand.Single().Code);
    }

    [Test] public static void WindReplacesMindControlWithoutResolvingItsDrawAndDamage()
    {
        var p = Play("h(79846) add(99550,LOCATION_SZONE,1) add(89631139,LOCATION_DECK,1)",
            new uint[] {79846}, "99550:wind=0,99550:rewrite=0");
        Assert.AreEqual(8000, p[0].LP);
        Assert.AreEqual(0, p[1].HandCount);
    }

    [Test] public static void WindForcesSpecificCommandAndBlocksFemaleWindOpponent()
    {
        var p = Play("add(99550,LOCATION_SZONE,1) add(46986414,LOCATION_GRAVE)", Array.Empty<uint>(),
            verify:"assert(not Duel.IsPlayerCanSpecialSummon(0))",
            source:(key, player, code) => key == "duelist_attribute" ? 8 : key == "duelist_aroused" ? 1 : 0);
        Assert.AreEqual(79846u, p[0].Hand.Single().Code);
    }

    [TestCase(5, 10, 0), TestCase(6, 9, 0), TestCase(6, 10, 1)]
    public static void WindLateChoiceRequiresBothRankAndGraveCount(int rank, int copies, int added)
    {
        var p = Play($"h(79846) add(99550,LOCATION_SZONE,1) for i=1,{copies} do add(79846,LOCATION_GRAVE) end",
            new uint[] {79846}, "99550:wind=0,99550:rewrite=" + copies,
            source:(key, player, code) => key == "wind_rank" ? rank : 0);
        Assert.AreEqual(added, p[0].DeckCount);
        Assert.AreEqual(added, p[1].DeckCount);
    }

    [Test] public static void ExpandingTrapNeedsFemaleForHandActivation()
    {
        Play("h(99551)", Array.Empty<uint>(), blocked:99551);
    }

    [Test] public static void ExpandingTrapGivesOpponentAnEquipOnTheirSpecialSummon()
    {
        var p = Play(@"h(99551) local tc=add(89631139,LOCATION_GRAVE,1)
trigger(m(46986414),function() Duel.SpecialSummon(tc,0,1,1,false,false,POS_FACEUP_ATTACK) end)",
            new uint[] {99551,46986414});
        Assert.AreEqual(199551u, p[1].Hand.Single().Code);
    }

    [Test] public static void EquipStacksAndZeroAttackDisablesWearer()
    {
        var p = Play(@"local tc=m(46986414) h(199551) h(199551)
local e=Effect.CreateEffect(tc)
e:SetType(EFFECT_TYPE_SINGLE)
e:SetCode(EFFECT_SET_BASE_ATTACK)
e:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
e:SetValue(1500)
tc:RegisterEffect(e)", new uint[] {199551,199551},
            "199551:expand=1,199551:burst=2",
            @"local tc=Duel.GetFieldCard(0,LOCATION_MZONE,0)
assert(Era.IsAroused(tc) and Era.IsSeedbed(tc) and tc:IsDisabled())");
        Assert.AreEqual(0, p[0].MZone[0].Attack);
    }

    [Test] public static void EquipRecyclesOnlyWithWind()
    {
        Play("add(199551,LOCATION_GRAVE)", Array.Empty<uint>(), blocked:199551);
        var p = Play("EraDuelistCode={} add(199551,LOCATION_GRAVE) add(99550,LOCATION_SZONE,1)", new uint[] {199551});
        Assert.AreEqual(79846u, p[0].Hand.Single().Code);
        Assert.AreEqual(199551u, p[0].Deck.Single().Code);
    }
}
