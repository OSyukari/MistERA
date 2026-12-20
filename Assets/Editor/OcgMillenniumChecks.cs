using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using NUnit.Framework;

public static class OcgMillenniumChecks
{
    public static void Run()
    {
        Asuna(); Karin(); Akane(); Toki(); Neru(); Koyuki(); Noa(); Yuuka();
        Rio(); RioPreservesFieldSpell(); AbiEshuh(); RapidAction(); Liberalist(); Rationalist();
    }

    const string Setup = @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function monster(id,seq) return Debug.AddCard(id,0,0,LOCATION_MZONE,seq or 0,POS_FACEUP_ATTACK,true) end
local function back(id,seq,p)
    local c=Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,seq or 0,POS_FACEUP,true)
    local e=Effect.CreateEffect(c)
    e:SetType(EFFECT_TYPE_SINGLE)
    e:SetCode(EFFECT_CHANGE_TYPE)
    e:SetValue(TYPE_SPELL+TYPE_CONTINUOUS)
    e:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_MSCHANGE)
    c:RegisterEffect(e)
    return c
end
local function hand(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_HAND,0,POS_FACEUP) end
local function deck(id) return Debug.AddCard(id,0,0,LOCATION_DECK,0,POS_FACEDOWN) end
local function grave(id) return Debug.AddCard(id,0,0,LOCATION_GRAVE,0,POS_FACEUP,true) end
";

    static OcgBoard Play(uint code, string cards, string check = null)
    {
        string root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        OcgLibrary.InitializeDefault(Path.Combine(root, "Data"));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(root, "Mods", "OcgScriptsEra",
            "Cards", "ERAOCG_original", "BlueArchiveMillennium.json")));
        string name = "millennium" + code + ".lua";
        var errors = new List<string>();
        void Capture(IntPtr handle, string text) => errors.Add(text);
        OcgLibrary.ScriptError += Capture;
        OcgLibrary.SetVirtualScript(name, Setup + cards + "\nDebug.ReloadFieldEnd()");
        try
        {
            using var duel = OcgDuel.Create(code);
            Assert.IsTrue(duel.LoadScript(name), string.Join("\n", errors));
            duel.Start();
            var p = new OcgPrompt();
            bool activated = false;
            for (int step = 0; step < 300 && !duel.Ended; step++)
            {
                duel.Process();
                Assert.IsEmpty(errors, code + " " + string.Join("\n", errors));
                for (int i = 0; i < duel.Length;)
                {
                    int len = OcgMsg.Length(duel.Buffer, i);
                    Assert.Greater(len, 0);
                    if (OcgPrompt.IsPrompt(duel.Buffer[i]))
                    {
                        p.Parse(duel.Buffer, i);
                        if (p.Kind == OcgPromptKind.IdleCommand)
                        {
                            if (activated)
                            {
                                if (check != null)
                                {
                                    OcgLibrary.SetVirtualScript(name, check);
                                    Assert.IsTrue(duel.LoadScript(name), string.Join("\n", errors));
                                }
                                var board = new OcgBoard();
                                board.Read(duel, true);
                                Assert.IsEmpty(errors, code + " " + string.Join("\n", errors));
                                return board;
                            }
                            uint action = code == 85900 ? 6000u : code == 6007 ? 65901u : code;
                            int index = p.Activatable.FindIndex(a => a.Card.Code == action);
                            Assert.GreaterOrEqual(index, 0, "Expected activation of " + action);
                            activated = true;
                            duel.Respond(p.Activate(index));
                        }
                        // Noa can immediately retrieve the newly placed Rio. Decline to inspect the swap.
                        else if (code == 6008 && p.Kind == OcgPromptKind.EffectYesNo && p.Card.Code == 6006)
                            duel.Respond(p.No());
                        else if (p.Kind == OcgPromptKind.SelectChain && activated && code == 85900 &&
                            p.Activatable.Exists(a => a.Card.Code == code))
                            duel.Respond(p.Chain(p.Activatable.FindIndex(a => a.Card.Code == code)));
                        else duel.Respond(OcgSimpleBot.Choose(p, 0, 0, null));
                    }
                    i += len;
                }
            }
            Assert.Fail("Did not return to idle after " + code);
            return null;
        }
        finally
        {
            OcgLibrary.ScriptError -= Capture;
            OcgLibrary.RemoveVirtualScript(name);
        }
    }

    [Test] public static void Asuna()
    {
        var b = Play(6000, "hand(6000) deck(6001)").Players[0];
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 6000));
        Assert.IsTrue(b.Grave.Any(c => c.Code == 6001));
    }

    [Test] public static void Karin()
    {
        var b = Play(6001, "monster(6000) grave(6001) hand(6004)").Players[0];
        Assert.IsTrue(b.SZone.Any(c => c?.Code == 6001 && c.FaceUp));
        Assert.IsTrue(b.Grave.Any(c => c.Code == 6004));
    }

    [Test] public static void Akane()
    {
        var b = Play(6002, "hand(6002) deck(6003) deck(6002)").Players[0];
        Assert.IsTrue(b.SZone.Any(c => c?.Code == 6003 && c.FaceUp));
        Assert.IsTrue(b.Grave.Any(c => c.Code == 6002));
    }

    [Test] public static void Toki()
    {
        var b = Play(6003, "back(6003) hand(6004)").Players[0];
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 6003));
        Assert.IsTrue(b.SZone.Any(c => c?.Code == 6004));
    }

    [Test] public static void Neru()
    {
        var b = Play(6004, "hand(6004) for i=0,4 do back(6001,i) end").Players[0];
        Assert.AreEqual(3500, b.MZone.Single(c => c?.Code == 6004).Attack);
    }

    [Test] public static void Koyuki()
    {
        var b = Play(6005, "back(6005)", @"
local c=Duel.GetFirstMatchingCard(Card.IsCode,1,LOCATION_MZONE,0,nil,6005)
assert(c and not c:IsCanBeLinkMaterial(nil) and not c:IsCanBeXyzMaterial(nil)
    and not c:IsCanBeRitualMaterial(nil))").Players[1];
        Assert.IsTrue(b.MZone.Single(c => c?.Code == 6005).Disabled);
    }

    [Test] public static void Noa()
    {
        var b = Play(6006, "monster(6006) hand(65901) deck(6004)").Players[0];
        Assert.IsTrue(b.SZone.Any(c => c?.Code == 6004));
        Assert.IsTrue(b.Grave.Any(c => c.Code == 65901));
    }

    [Test] public static void Yuuka()
    {
        var b = Play(6007, "monster(6007) hand(65901) grave(6007) deck(85900)");
        Assert.IsTrue(b.Players[0].SZone.Any(c => c?.Code == 85900 && !c.FaceUp));
    }

    [Test] public static void Rio()
    {
        var b = Play(6008, "monster(6008) back(6006)", @"
local c=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_MZONE,0,nil,6006)
assert(c and c:GetOriginalLink()==3 and c:IsLink(2) and c:GetLink()==2 and aux.GetLinkCount(c)==1+2*0x10000)").Players[0];
        var noa = b.MZone.Single(c => c?.Code == 6006);
        Assert.AreEqual(2, noa.Link);
        Assert.AreEqual(7, noa.LinkMarker);
        Assert.IsTrue(b.SZone.Any(c => c?.Code == 6008));
    }

    [Test] public static void RioPreservesFieldSpell()
    {
        var b = Play(65901, @"hand(65901) grave(6008)
Debug.AddCard(85900,1,1,LOCATION_SZONE,0,POS_FACEDOWN)
Debug.AddCard(99543666,1,1,LOCATION_SZONE,5,POS_FACEUP)").Players[1];
        Assert.IsTrue(b.Grave.Any(c => c.Code == 85900));
        Assert.AreEqual(99543666u, b.SZone[5]?.Code);
    }

    [Test] public static void AbiEshuh()
    {
        var b = Play(16003, "monster(6001) back(16003)", @"
local c=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_MZONE,0,nil,16003)
assert(c and c:IsHasEffect(EFFECT_PIERCE) and c:IsHasEffect(EFFECT_CANNOT_BE_EFFECT_TARGET))").Players[0];
        Assert.AreEqual(3400, b.MZone.Single(c => c?.Code == 16003).Attack);
    }

    [Test] public static void RapidAction()
    {
        var b = Play(65900, "hand(65900) deck(6004)").Players[0];
        Assert.IsTrue(b.SZone.Any(c => c?.Code == 6004 && (c.Type & OcgEraCards.TypeContinuous) != 0));
    }

    [Test] public static void Liberalist()
    {
        var b = Play(65901, "hand(65901) grave(6000)").Players[0];
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 6000));
    }

    [Test] public static void Rationalist()
    {
        var b = Play(85900, "hand(6000) back(6005,0,1) hand(85900,1)");
        Assert.IsTrue(b.Players[0].Grave.Any(c => c.Code == 6000));
        Assert.IsTrue(b.Players[1].Grave.Any(c => c.Code == 6005));
        Assert.IsTrue(b.Players[1].Grave.Any(c => c.Code == 85900));
    }
}
