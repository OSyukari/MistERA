using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using NUnit.Framework;

public static class OcgTrinityChecks
{
    public static void Run()
    {
        Ichika(); IchikaTokenXyz(); EraTokenOverlay(); EraTokenZoneChanges();
        Mashiro(); Hasumi(); Tsurugi(); Serina(); Hanae(); Mine();
        Mari(); Hinata(); Sakurako(); Seia(); Nagisa(); Mika();
        Gladiolus(); DressCode(); SweetFruit(); Noblesse(); Benedictio();
    }

    const string Setup = @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function m(id,seq,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_MZONE,seq or 0,POS_FACEUP_ATTACK,true) end
local function h(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_HAND,0,POS_FACEUP) end
local function d(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_DECK,0,POS_FACEDOWN) end
local function g(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_GRAVE,0,POS_FACEUP,true) end
local function x(id) return Debug.AddCard(id,0,0,LOCATION_EXTRA,0,POS_FACEDOWN) end
local function st(id,set) return Debug.AddCard(id,0,0,LOCATION_SZONE,0,set and POS_FACEDOWN or POS_FACEUP,true) end
";

    static OcgPlayerBoard Play(uint action, string cards, uint chain = 0, bool summon = false, string check = null,
        uint select = 0, bool declineRecruit = false, uint followUpSummon = 0, bool expectSet = false)
    {
        string root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        OcgLibrary.InitializeDefault(Path.Combine(root, "Data"));
        foreach (string school in new[] { "Trinity", "Millennium" })
            OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(root, "Mods", "OcgScriptsEra",
                "Cards", "ERAOCG_original", "BlueArchive" + school + ".json")));
        string name = "trinity" + action + ".lua";
        var errors = new List<string>();
        void Capture(IntPtr handle, string text) => errors.Add(text);
        OcgLibrary.ScriptError += Capture;
        OcgLibrary.SetVirtualScript(name, Setup + cards + "\nDebug.ReloadFieldEnd()");
        try
        {
            using var duel = OcgDuel.Create(action);
            Assert.IsTrue(duel.LoadScript(name), string.Join("\n", errors));
            duel.Start();
            var p = new OcgPrompt();
            bool done = false;
            for (int step = 0; step < 300 && !duel.Ended; step++)
            {
                duel.Process();
                Assert.IsEmpty(errors, cards + "\n" + string.Join("\n", errors));
                for (int i = 0; i < duel.Length;)
                {
                    int len = OcgMsg.Length(duel.Buffer, i);
                    Assert.Greater(len, 0);
                    if (OcgPrompt.IsPrompt(duel.Buffer[i]))
                    {
                        p.Parse(duel.Buffer, i);
                        if (p.Kind == OcgPromptKind.IdleCommand)
                        {
                            if (done)
                            {
                                if (followUpSummon != 0)
                                {
                                    int index = p.SpSummonable.FindIndex(c => c.Code == followUpSummon);
                                    Assert.GreaterOrEqual(index, 0, "Expected Special Summon of " + followUpSummon);
                                    followUpSummon = 0;
                                    duel.Respond(p.SpSummon(index));
                                    i += len;
                                    continue;
                                }
                                if (check != null)
                                {
                                    OcgLibrary.SetVirtualScript(name, check);
                                    Assert.IsTrue(duel.LoadScript(name), string.Join("\n", errors));
                                }
                                var board = new OcgBoard();
                                board.Read(duel, true);
                                Assert.IsEmpty(errors, string.Join("\n", errors));
                                return board.Players[0];
                            }
                            int n = summon ? p.Summonable.FindIndex(c => c.Code == action)
                                : p.Activatable.FindIndex(a => a.Card.Code == action);
                            Assert.GreaterOrEqual(n, 0, "Expected " + action + " in " + cards);
                            if (expectSet) Assert.IsTrue(p.MSettable.Exists(c => c.Code == action), "Expected Monster Set");
                            done = true;
                            duel.Respond(summon ? p.Summon(n) : p.Activate(n));
                        }
                        else if (p.Kind == OcgPromptKind.SelectCard && select != 0 && p.Min == 1 &&
                            p.Cards.Exists(a => a.Card.Code == select))
                            duel.Respond(p.Select(new[] { p.Cards.FindIndex(a => a.Card.Code == select) }));
                        else if (declineRecruit && p.Kind == OcgPromptKind.EffectYesNo &&
                            p.Card.Code == 6015 && p.Card.Location == OcgLocation.MZone)
                            duel.Respond(p.No());
                        else if (declineRecruit && p.Kind == OcgPromptKind.SelectChain &&
                            p.Activatable.Exists(a => a.Card.Code == 6015 && a.Card.Location == OcgLocation.MZone))
                            duel.Respond(p.Pass());
                        else if (p.Kind == OcgPromptKind.SelectChain && done && chain != 0 &&
                            p.Activatable.Exists(a => a.Card.Code == chain))
                            duel.Respond(p.Chain(p.Activatable.FindIndex(a => a.Card.Code == chain)));
                        else duel.Respond(OcgSimpleBot.Choose(p, 0, 0, null));
                    }
                    i += len;
                }
            }
            Assert.Fail("Unable to resolve " + cards);
            return null;
        }
        finally
        {
            OcgLibrary.ScriptError -= Capture;
            OcgLibrary.RemoveVirtualScript(name);
        }
    }

    [Test] public static void Ichika()
    {
        var b = Play(6010, "m(6010) d(6011)");
        Assert.AreEqual(900, b.MZone.Single(c => c?.Code == 106010).Attack);
        Assert.IsTrue(b.Grave.Any(c => c.Code == 6011));
    }

    [Test] public static void IchikaTokenXyz()
    {
        var b = Play(6010, "m(6010) m(6010,1) d(6011) x(6013)", followUpSummon: 6013);
        CollectionAssert.AreEquivalent(new uint[] { 6010, 6010, 106010 },
            b.MZone.Single(c => c?.Code == 6013).Overlay);
    }

    [Test] public static void EraTokenOverlay()
    {
        var b = Play(6010, @"
m(6010) d(6011)
local a,b=m(6013,1),m(6013,2)
local token,sheep=m(106010,3),m(73915052,4)
local e=Effect.GlobalEffect()
e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
e:SetCode(EVENT_ADJUST)
e:SetOperation(function(e)
    e:Reset()
    assert(sheep:IsType(TYPE_TOKEN) and not sheep:IsCanOverlay(0) and not sheep:IsCanBeXyzMaterial(a))
    assert(token:IsType(TYPE_TOKEN) and token:IsCanOverlay(0) and token:IsCanBeXyzMaterial(a))
    local lock=Effect.CreateEffect(token)
    lock:SetType(EFFECT_TYPE_SINGLE)
    lock:SetCode(EFFECT_CANNOT_BE_XYZ_MATERIAL)
    lock:SetValue(1)
    token:RegisterEffect(lock)
    assert(not token:IsCanBeXyzMaterial(a))
    lock:Reset()
    Duel.Overlay(a,token)
    assert(token:IsCanOverlay(0) and a:GetOverlayCount()==1)
    Duel.Overlay(b,token)
    assert(a:GetOverlayCount()==0 and b:GetOverlayCount()==1)
    b:RemoveOverlayCard(0,1,1,REASON_EFFECT)
    assert(b:GetOverlayCount()==0 and token:IsLocation(LOCATION_GRAVE) and token:IsType(TYPE_TOKEN))
end)
Duel.RegisterEffect(e,0)");
        Assert.AreEqual(1, b.Grave.Count(c => c.Code == 106010), "Detached ERA token persisted");
        Assert.AreEqual(1, b.MZone.Count(c => c?.Code == 106010), "Ichika summoned a fresh token");
    }

    [Test] public static void EraTokenZoneChanges()
    {
        var b = Play(106010, @"
local sheep=m(73915052,0,1)
local e=Effect.GlobalEffect()
e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
e:SetCode(EVENT_ADJUST)
e:SetOperation(function(e)
    e:Reset()
    Era.SetGender(sheep,sheep,ERA_GENDER_FUTANARI)
    local token=Era.CreateCardCopy(0,106010,Era.CopyIdentity(sheep))
    assert(not sheep:IsAbleToGraveAsCost() and not sheep:IsCanTurnSet())
    Duel.SendtoGrave(sheep,REASON_EFFECT)
    assert(sheep:GetLocation()==0,'ordinary token vanished')
    assert(Duel.SpecialSummon(token,0,0,0,false,false,POS_FACEUP_ATTACK)==1)
    assert(token:IsType(TYPE_TOKEN) and token:IsCanTurnSet())
    assert(token:IsAbleToGraveAsCost() and token:IsAbleToDeckAsCost() and token:IsAbleToHandAsCost())
    Duel.SendtoGrave(token,REASON_COST)
    assert(token:IsLocation(LOCATION_GRAVE) and token:IsReason(REASON_COST))
    assert(Duel.SpecialSummon(token,0,0,0,false,false,POS_FACEUP_DEFENSE)==1,'revival')
    Duel.Remove(token,POS_FACEDOWN,REASON_EFFECT)
    assert(token:IsLocation(LOCATION_REMOVED) and token:IsFacedown())
    Duel.SendtoDeck(token,0,SEQ_DECKTOP,REASON_COST)
    assert(token:IsLocation(LOCATION_DECK))
    Duel.SendtoHand(token,0,REASON_COST)
    assert(token:IsLocation(LOCATION_HAND))
end)
Duel.RegisterEffect(e,0)", summon: true, expectSet: true, check: @"
local token=Duel.GetFieldGroup(0,LOCATION_MZONE,0):GetFirst()
assert(token:IsType(TYPE_TOKEN) and token:IsSummonType(SUMMON_TYPE_NORMAL))
assert(Era.OriginCode(token)==73915052 and Era.OriginOwner(token)==1)
assert(Era.Gender(token)==ERA_GENDER_FUTANARI)");
        Assert.AreEqual(1, b.MZone.Count(c => c?.Code == 106010));
    }

    [Test] public static void Mashiro()
    {
        var b = Play(65906, "h(65906) d(6011) d(6012)", 6011, select: 6011);
        Assert.IsTrue(b.Grave.Any(c => c.Code == 6011));
        Assert.IsTrue(b.Hand.Any(c => c.Code == 6012));
    }

    [Test] public static void Hasumi()
    {
        var b = Play(6012, "h(6012) h(65909) d(65906)");
        Assert.AreEqual(4000, b.LP);
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 6012));
        Assert.IsTrue(b.Hand.Any(c => c.Code == 65906));
    }

    [Test] public static void Tsurugi()
    {
        var b = Play(6010, "m(6013) m(6010,1) d(6011) h(6011,1)", 6011);
        Assert.AreEqual(2800, b.MZone.Single(c => c?.Code == 6013).Attack);
        Assert.AreEqual(8300, b.LP);
    }

    [Test] public static void Serina()
    {
        var b = Play(6014, "h(6014) d(65907)", 6014, true);
        Assert.IsTrue(b.Grave.Any(c => c.Code == 65907));
    }

    [Test] public static void Hanae()
    {
        const string setup = "m(6017) g(6010) h(6015)";
        var b = Play(6010, setup, 6015, declineRecruit: true);
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 6015));
        Assert.IsTrue(b.Deck.Any(c => c.Code == 6010));
        var recruited = Play(6010, setup, 6015).MZone.Single(c => c?.Code == 6010);
        Assert.IsFalse(recruited.Attacking);
        Assert.IsTrue(recruited.Disabled);
    }

    [Test] public static void Mine()
    {
        var b = Play(6010, "m(6016) g(6010)");
        Assert.AreEqual(3000, b.MZone.Single(c => c?.Code == 6016).Attack);
    }

    [Test] public static void Mari()
    {
        var b = Play(6017, "h(6017) m(6010) d(6014) d(65907)", 6017);
        Assert.IsTrue(b.Hand.Any(c => c.Code == 6010));
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 6014));
        Assert.IsTrue(b.Deck.Any(c => c.Code == 65907));
    }

    [Test] public static void Hinata()
    {
        var b = Play(6018, "m(6018) d(65909)");
        CollectionAssert.AreEquivalent(new uint[] { 6018, 65909 }, b.Hand.Select(c => c.Code));
    }

    [Test] public static void Sakurako()
    {
        var b = Play(6017, "m(6019) m(6010,1) h(6017) m(6005,0,1)", 6019);
        var stolen = b.MZone.Single(c => c?.Code == 6005);
        Assert.AreEqual(3, stolen.Link);
        Assert.AreEqual(0, stolen.Attack);
        Assert.IsTrue(b.Hand.Any(c => c.Code == 6017));
    }

    [Test] public static void Seia()
    {
        var b = Play(65906, "m(6020,0,1) h(65906) d(6014)", 6020);
        Assert.AreEqual(8000, b.LP);
        Assert.IsTrue(b.Deck.Any(c => c.Code == 6014));
    }

    [Test] public static void Nagisa()
    {
        Play(6014, "m(6021) g(6013) g(6016) g(6019) h(6014) st(65908)", summon: true, check: @"
local c=Duel.GetFieldCard(0,LOCATION_MZONE,0)
local spell=Duel.GetFieldCard(0,LOCATION_SZONE,0):GetActivateEffect()
assert(spell and c:IsImmuneToEffect(spell))");
    }

    [Test] public static void Mika()
    {
        var b = Play(6014, "m(6022) g(6013) g(6016) g(6019) h(6014)", summon: true);
        Assert.AreEqual(4500, b.MZone.Single(c => c?.Code == 6022).Attack);
    }

    [Test] public static void Gladiolus()
    {
        var b = Play(65906, "h(65906) d(6014)");
        Assert.AreEqual(9800, b.LP);
        Assert.IsTrue(b.Grave.Any(c => c.Code == 6014));
    }

    [Test] public static void DressCode()
    {
        var b = Play(65907, "m(6014) g(65907) d(6010,1)");
        Assert.IsTrue(b.SZone.Any(c => c?.Code == 65907 && !c.FaceUp));
    }

    [Test] public static void SweetFruit()
    {
        var b = Play(6017, "st(65908) h(6017) x(6019) d(6018)", 65908);
        Assert.IsTrue(b.Hand.Any(c => c.Code == 65908));
        Assert.IsTrue(b.Hand.Any(c => c.Code == 6018));
    }

    [Test] public static void Noblesse()
    {
        var b = Play(65909, "h(65909) m(6013) m(6016,1) m(6019,2) x(6022) d(65910)");
        Assert.AreEqual(4500, b.MZone.Single(c => c?.Code == 6022).Attack);
        Assert.IsTrue(b.SZone.Any(c => c?.Code == 65910));
    }

    [Test] public static void Benedictio()
    {
        var b = Play(65910, "st(65910,true) m(6020) g(6010) g(6014) g(6017) x(6022)");
        Assert.IsTrue(b.SZone.Any(c => c?.Code == 6022 && c.FaceUp));
        Assert.AreEqual(3, b.DeckCount);
    }
}
