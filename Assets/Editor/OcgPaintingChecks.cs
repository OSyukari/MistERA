using System;
using System.Collections.Generic;
using System.IO;
using MistEra.Duels.Ocg;
using NUnit.Framework;

public static class OcgPaintingChecks
{
    const string Setup = @"
EraGenderTable={[89631139]=1}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function add(code,loc,p,pos)
    return Debug.AddCard(code,p or 0,p or 0,loc,0,pos or POS_FACEUP_ATTACK,true)
end
local function tag(c,value)
    local effect=Effect.CreateEffect(c)
    effect:SetType(EFFECT_TYPE_SINGLE)
    effect:SetCode(EFFECT_ADD_SETCODE)
    effect:SetValue(value)
    c:RegisterEffect(effect)
end
";
    static void Play(string setup, uint action, string verify, string[] expected, bool twice = false, bool noSecond = false,
        int participant = 89631139)
    {
        string root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        OcgLibrary.InitializeDefault(Path.Combine(root, "Data"));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(root, "Mods", "OcgScriptsEra",
            "Cards", "ERAOCG_nsfw", "EraCrossSupport.json")));
        const string script = "painting_checks.lua";
        var errors = new List<string>();
        var notices = new List<string>();
        var args = new List<int>();
        void Capture(IntPtr handle, string text) => errors.Add(text);
        OcgLibrary.ScriptError += Capture;
        OcgLibrary.SetVirtualScript(script, Setup + setup + "\nDebug.ReloadFieldEnd()");
        try
        {
            using var duel = OcgDuel.Create(490 + action);
            Assert.IsTrue(duel.LoadScript(script), string.Join("\n", errors));
            duel.Start();
            var p = new OcgPrompt();
            int actions = twice ? 2 : 1;
            for (int n = 0; n < 300 && !duel.Ended; n++)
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
                            Assert.AreEqual(1, args[2]);
                            Assert.AreEqual(participant, args[4]);
                            notices.Add(key + ":" + args[1]);
                        }
                    }
                    else if (OcgPrompt.IsPrompt(duel.Buffer[i]))
                    {
                        p.Parse(duel.Buffer, i);
                        if (p.Kind == OcgPromptKind.IdleCommand)
                        {
                            int k = p.Activatable.FindIndex(a => a.Card.Code == action);
                            if (actions == 0)
                            {
                                if (noSecond) Assert.AreEqual(-1, k, "Cannot search an animating Painting");
                                OcgLibrary.SetVirtualScript(script, verify);
                                Assert.IsTrue(duel.LoadScript(script), string.Join("\n", errors));
                                Assert.IsEmpty(errors, string.Join("\n", errors));
                                CollectionAssert.AreEqual(expected, notices);
                                return;
                            }
                            Assert.GreaterOrEqual(k, 0, "Missing action " + action);
                            actions--;
                            duel.Respond(p.Activate(k));
                        }
                        else if (p.Kind == OcgPromptKind.SelectChain && p.Activatable.Exists(a => a.Card.Code == 79920))
                            duel.Respond(p.Chain(p.Activatable.FindIndex(a => a.Card.Code == 79920)));
                        else if (p.Kind == OcgPromptKind.EffectYesNo || p.Kind == OcgPromptKind.YesNo) duel.Respond(p.Yes());
                        else duel.Respond(OcgSimpleBot.Choose(p, 0, 0, null));
                    }
                    i += len;
                }
            }
            Assert.Fail("Missing final idle command for " + setup);
        }
        finally
        {
            OcgLibrary.RemoveVirtualScript(script);
            OcgLibrary.ScriptError -= Capture;
        }
    }

    [Test] public static void SlimePaintingUsesOpponentGrave()
    {
        Play(@"painting=add(79702,LOCATION_HAND)
body=add(89631139,LOCATION_GRAVE,1)",79702,@"
assert(painting:IsLocation(LOCATION_MZONE) and painting:IsCode(79702) and painting:IsCode(89631139))
assert(painting:GetAttack()==1900 and painting:GetLevel()==5 and painting:IsAttribute(ATTRIBUTE_WATER))
assert(Era.OriginOwner(painting)==1 and Era.OriginCode(painting)==89631139)
assert(body:IsLocation(LOCATION_SZONE) and body:IsControler(1) and Era.IsSeedbed(body))",
            new[]{"duel:79702:painting_capture:300"});
    }

    [Test] public static void SlimePaintingCanCaptureFemaleTrap()
    {
        Play(@"EraGenderTable[99710]=1
painting=add(79702,LOCATION_HAND)
body=add(99710,LOCATION_GRAVE)",79702,@"
assert(painting:IsCode(99710) and Era.OriginCode(painting)==99710)
assert(body:IsLocation(LOCATION_SZONE) and Era.IsSeedbed(body))",
            new[]{"duel:79702:painting_capture:300"},participant:99710);
    }

    [Test] public static void SlimePaintingSpendsSeedbedToDestroy()
    {
        Play(@"painting=add(79702,LOCATION_HAND)
body=add(89631139,LOCATION_GRAVE)
back=add(79920,LOCATION_SZONE,1,POS_FACEDOWN)",79702,@"
assert(body:IsLocation(LOCATION_GRAVE) and body:IsReason(REASON_EFFECT))
assert(back:IsLocation(LOCATION_GRAVE) and back:IsReason(REASON_DESTROY))",
            new[]{"duel:79702:painting_capture:300"},twice:true);
    }

    [Test] public static void PrincessCapturesButCannotSearchAnimatingPainting()
    {
        Play(@"painting=add(99710,LOCATION_SZONE,0,POS_FACEDOWN)
body=add(89631139,LOCATION_MZONE,1)
add(79702,LOCATION_DECK)",99710,@"
assert(painting:IsLocation(LOCATION_MZONE) and painting:IsCode(99710) and painting:IsCode(89631139))
assert(painting:GetAttack()==2300 and painting:GetLevel()==2 and painting:IsAttribute(ATTRIBUTE_DARK))
assert(body:IsLocation(LOCATION_SZONE) and body:IsControler(0) and Era.IsSeedbed(body))",
            new[]{"duel:99710:painting_capture:300"},noSecond:true);
    }

    [Test] public static void PrincessReturnsAndSearchesNonAnimatingPainting()
    {
        // This pack has no non-animating Painting, so supply its category on an ordinary spell in this duel only.
        Play(@"painting=add(99710,LOCATION_SZONE,0,POS_FACEDOWN)
body=add(89631139,LOCATION_DECK)
spell=add(79920,LOCATION_DECK)
tag(spell,SET_ERA_PAINTING)",99710,@"
assert(body:IsLocation(LOCATION_GRAVE) and body:IsReason(REASON_COST))
assert(painting:IsLocation(LOCATION_SZONE) and painting:IsFaceup() and painting:IsType(TYPE_TRAP))
assert(not painting:IsCode(89631139) and Era.OriginCode(painting)==99710)
assert(spell:IsLocation(LOCATION_HAND))",new[]{"duel:99710:painting_capture:300"},twice:true);
    }

    [Test] public static void SuitEquipsAcrossField()
    {
        Play(@"suit=add(79920,LOCATION_HAND)
body=add(89631139,LOCATION_MZONE,1)",79920,"assert(suit:GetEquipTarget()==body)",
            new[]{"duel:79920:suit_caress:50","duel:79920:suit_display:150"});
    }

    const string Reaction = @"
body=add(89631139,LOCATION_MZONE,1)
suit=add(79920,LOCATION_SZONE)
assert(Debug.PreEquip(suit,body))
add(79702,LOCATION_HAND)
local trigger=Effect.CreateEffect(body)
trigger:SetCode(EVENT_SPSUMMON_SUCCESS)
trigger:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
trigger:SetRange(LOCATION_MZONE)
trigger:SetOperation(function() Duel.Recover(1,100,REASON_EFFECT) end)
body:RegisterEffect(trigger)
";
    [Test] public static void SuitBoostsAlcOnlyForOpponentEffect()
    {
        Play(Reaction+"tag(body,SET_DOT_ALC)",79702,"assert(body:GetAttack()==3500)",Array.Empty<string>());
    }

    [Test] public static void SuitPlacesDepletedMonsterInOwnersBackRow()
    {
        Play(Reaction+@"
local atk=Effect.CreateEffect(body)
atk:SetType(EFFECT_TYPE_SINGLE)
atk:SetCode(EFFECT_SET_ATTACK)
atk:SetValue(500)
body:RegisterEffect(atk)",79702,@"
assert(body:IsLocation(LOCATION_SZONE) and body:IsControler(1) and Era.IsSeedbed(body))",
            new[]{"duel:79920:suit_caress:50","duel:79920:suit_seedbed:500"});
    }

    [Test] public static void SuitReturnsAfterOpponentSpecialSummon()
    {
        Play(@"body=add(89631139,LOCATION_MZONE)
tag(body,SET_TENTACLE)
suit=add(79920,LOCATION_GRAVE)
local summoned=add(46986414,LOCATION_HAND,1)
local summon=Effect.CreateEffect(body)
summon:SetType(EFFECT_TYPE_IGNITION)
summon:SetRange(LOCATION_MZONE)
summon:SetOperation(function() Duel.SpecialSummon(summoned,0,1,1,false,false,POS_FACEUP_ATTACK) end)
body:RegisterEffect(summon)",89631139,"assert(suit:GetEquipTarget()==body)",new[]{"duel:79920:suit_display:100"});
    }
}
