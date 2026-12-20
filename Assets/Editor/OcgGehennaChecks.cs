using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using NUnit.Framework;

public static class OcgGehennaChecks
{
    public static void Run()
    {
        Akari(); Junko(); Izumi(); Haruna(); Megu(); Kasumi();
        Chinatsu(); Iori(); Ako(); AkoAwakening(); Hina(); HinaDeparture(); Taste(); Explosions(); Wings(); Finale();
    }

    static string Card(int id, string zone, int slot = 0, int seat = 0)
    {
        string pos = zone == "EXTRA" || zone == "DECK" ? "POS_FACEDOWN" : "POS_FACEUP_ATTACK";
        return $"Debug.AddCard({id},{seat},{seat},LOCATION_{zone},{slot},{pos})\n";
    }

    // Drive main-phase actions and let their triggers and subchoices finish.
    static OcgBoard Play(string setup, uint action, uint choose = 0, bool xyz = false, bool triggers = false,
        uint followUp = 0, string check = null)
    {
        string root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        string cards = Path.Combine(root, "Mods", "OcgScriptsEra", "Cards");
        OcgLibrary.InitializeDefault(Path.Combine(root, "Data"));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(cards,"ERAOCG_original","BlueArchiveGehenna.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(cards,"ERAOCG_nsfw","EraSlaveTokens.json")));
        var errors = new List<string>();
        void Capture(IntPtr duel, string text) => errors.Add(text);
        string file = "check_gehenna_" + action + ".lua";
        OcgLibrary.ScriptError += Capture;
        OcgLibrary.SetVirtualScript(file, @"Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
" + setup + "Debug.ReloadFieldEnd()");
        try
        {
            using (var duel = OcgDuel.Create(action))
            {
                Assert.IsTrue(duel.LoadScript(file), string.Join("\n", errors));
                duel.Start();
                var p = new OcgPrompt();
                bool played = false;
                for (int step = 0; step < 150; step++)
                {
                    duel.Process();
                    Assert.IsEmpty(errors, action + " " + string.Join("\n", errors));
                    for (int o = 0; o < duel.Length;)
                    {
                        var b = duel.Buffer;
                        int n = OcgMsg.Length(b,o);
                        if (n <= 0) break;
                        if (OcgPrompt.IsPrompt(b[o]))
                        {
                            p.Parse(b,o);
                            if (p.Kind == OcgPromptKind.IdleCommand)
                            {
                                if (played && followUp != 0)
                                {
                                    action = followUp;
                                    followUp = 0;
                                    played = false;
                                }
                                if (played)
                                {
                                    if (check != null)
                                    {
                                        string verify = "verify_" + file;
                                        OcgLibrary.SetVirtualScript(verify,check);
                                        try { Assert.IsTrue(duel.LoadScript(verify), string.Join("\n", errors)); }
                                        finally { OcgLibrary.RemoveVirtualScript(verify); }
                                    }
                                    var board = new OcgBoard();
                                    board.Read(duel,true);
                                    Assert.IsEmpty(errors, string.Join("\n", errors));
                                    return board;
                                }
                                int index = xyz ? p.SpSummonable.FindIndex(x => x.Code == action)
                                    : p.Activatable.FindIndex(x => x.Card.Code == action);
                                Assert.GreaterOrEqual(index,0,"Gehenna action " + action);
                                duel.Respond(xyz ? p.SpSummon(index) : p.Activate(index));
                                played = true;
                            }
                            else if (p.Kind == OcgPromptKind.SelectCard && p.Min <= 1 && choose != 0 &&
                                p.Cards.Exists(x => x.Card.Code == choose))
                                duel.Respond(p.Select(new[] { p.Cards.FindIndex(x => x.Card.Code == choose) }));
                            else if (p.Kind == OcgPromptKind.EffectYesNo)
                                duel.Respond(triggers ? p.Yes() : p.No());
                            else if (p.Kind == OcgPromptKind.SelectChain && triggers && p.Activatable.Count > 0)
                                duel.Respond(p.Chain(0));
                            else duel.Respond(OcgSimpleBot.Choose(p,0,0,null));
                        }
                        o += n;
                    }
                }
                throw new AssertionException("Gehenna action did not settle " + action + " " + p.Kind);
            }
        }
        finally
        {
            OcgLibrary.ScriptError -= Capture;
            OcgLibrary.RemoveVirtualScript(file);
        }
    }

    static OcgCardInfo Monster(OcgBoard b, uint code) =>
        b.Players[0].MZone.Single(c => c != null && c.Code == code);

    [Test] public static void Akari()
    {
        var b = Play(Card(6025,"MZONE")+Card(6026,"DECK"),6025);
        Assert.AreEqual(6, Monster(b,6025).Level);
        Assert.AreEqual(6026,b.Players[0].Grave.Single().Code);
    }
    [Test] public static void Junko()
    {
        var b = Play(Card(6026,"MZONE")+Card(6025,"DECK")+Card(65917,"HAND"),6026,65917);
        Assert.AreEqual(6, Monster(b,6026).Level);
        Assert.AreEqual(6025,b.Players[0].Hand.Single().Code);
    }
    [Test] public static void Izumi()
    {
        var b = Play(Card(6027,"MZONE")+Card(6029,"GRAVE")+Card(65917,"HAND"),6027,65917);
        Assert.AreEqual(6, Monster(b,6027).Level);
        Assert.AreEqual(6029,b.Players[0].Hand.Single().Code);
    }
    [Test] public static void Haruna()
    {
        var b = Play(Card(6031,"MZONE")+Card(6032,"MZONE",1)+Card(6028,"EXTRA")+Card(65917,"HAND")+
            Card(6029,"MZONE",0,1)+Card(6032,"HAND",0,1),6028,65917,true,true);
        Assert.AreEqual(2,Monster(b,6028).Overlay.Count);
        Assert.AreEqual(6032,b.Players[1].Grave.Single().Code);
    }
    [Test] public static void Megu()
    {
        var b = Play(Card(6029,"MZONE")+Card(65917,"SZONE",0,1),6029);
        Assert.AreEqual(65917,b.Players[1].Grave.Single().Code);
    }
    [Test] public static void Kasumi()
    {
        var b = Play(Card(6030,"MZONE")+Card(65917,"SZONE"),6030);
        Assert.IsTrue(b.Players[0].SZone.Any(x => x?.Code == 106030));
        Assert.AreEqual(1100,Monster(b,6030).Attack);
    }
    [Test] public static void Chinatsu()
    {
        var b = Play(Card(6031,"HAND")+Card(6032,"DECK"),6031);
        Assert.AreEqual(6032,b.Players[0].Hand.Single().Code);
        Assert.AreEqual(6031,b.Players[0].Grave.Single().Code);
    }
    [Test] public static void Iori()
    {
        var b = Play(Card(6032,"HAND")+Card(65917,"HAND",1),6032,65917);
        Assert.AreEqual(2200,Monster(b,6032).Attack);
        Assert.AreEqual(65917,b.Players[0].Grave.Single().Code);
    }
    [Test] public static void Ako()
    {
        var b = Play(Card(6031,"MZONE")+Card(6032,"MZONE",1)+Card(6033,"EXTRA"),6033,xyz:true);
        CollectionAssert.AreEquivalent(new uint[] {6031,6032},Monster(b,6033).Overlay);
    }
    [Test] public static void AkoAwakening()
    {
        // Supply two summons. Ako must generate her material on the first, then spend it on the second.
        Play(@"
local ako=Debug.AddCard(6033,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
local source=Debug.AddCard(6031,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
local hina=Debug.AddCard(6034,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
local enemy=Debug.AddCard(6032,1,1,LOCATION_DECK,0,POS_FACEDOWN)
local summon=Effect.CreateEffect(source)
summon:SetType(EFFECT_TYPE_IGNITION)
summon:SetRange(LOCATION_MZONE)
summon:SetOperation(function()
    if hina:IsLocation(LOCATION_EXTRA) then
        Duel.SpecialSummon(hina,0,0,0,true,true,POS_FACEUP_ATTACK)
    else
        assert(ako:GetOverlayCount()==1 and ako:GetFlagEffect(6033)>0)
        Duel.SpecialSummon(enemy,0,0,1,false,false,POS_FACEUP_ATTACK)
    end
end)
source:RegisterEffect(summon)
",6031,triggers:true,followUp:6031,check:@"
local ako=Duel.GetFieldCard(0,LOCATION_MZONE,0)
local enemy=Duel.GetFirstMatchingCard(Card.IsCode,0,0,LOCATION_MZONE,nil,6032)
assert(ako:GetOverlayCount()==0 and enemy and enemy:IsDisabled())
assert(not enemy:IsCanBeRitualMaterial(nil) and not enemy:IsCanBeLinkMaterial(nil))
assert(not enemy:IsCanBeXyzMaterial(nil) and not enemy:IsCanBeFusionMaterial(nil))");
    }

    [Test] public static void Hina()
    {
        var b = Play(Card(6025,"MZONE")+Card(6034,"EXTRA")+
            "Era.Gehenna.count=5\nEra.Gehenna.turn=1\n",6034,xyz:true,triggers:true);
        var hina = Monster(b,6034);
        Assert.AreEqual(6,hina.Overlay.Count);
        Assert.IsTrue(hina.Overlay.All(x => x == 100050));
        Assert.AreEqual(6000,hina.Attack);
    }
    [Test] public static void HinaDeparture()
    {
        // Banish Hina by a separate fixture effect, then resolve her actual leave-field trigger.
        var b = Play(Card(6028,"EXTRA")+Card(6030,"EXTRA")+@"
local hina=Debug.AddCard(6034,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
local leave=Effect.CreateEffect(hina)
leave:SetType(EFFECT_TYPE_IGNITION)
leave:SetRange(LOCATION_MZONE)
leave:SetOperation(function() Duel.Remove(hina,POS_FACEUP,REASON_EFFECT) end)
hina:RegisterEffect(leave)
",6034,triggers:true);
        Assert.AreEqual(6034,b.Players[0].Extra.Single().Code);
        Assert.AreEqual(100050,Monster(b,6028).Overlay.Single());
        Assert.AreEqual(100050,Monster(b,6030).Overlay.Single());
    }
    [Test] public static void Taste()
    {
        var b = Play(Card(65915,"HAND")+Card(6025,"DECK"),65915,triggers:true);
        Assert.AreEqual(0,Monster(b,6025).Attack);
        Assert.AreEqual(0,Monster(b,6025).Defense);
    }
    [Test] public static void Explosions()
    {
        var b = Play(Card(6029,"MZONE")+Card(65916,"SZONE"),6029,triggers:true);
        Assert.IsTrue(b.Players[0].SZone.Any(x => x?.Code == 106030));
        Assert.AreEqual(1,b.Players[1].SZone.Single(x => x?.Code == 65916).Owner);
        // Observe the second destruction before the new owner's mandatory trigger can move the Spell again.
        Play(Card(6029,"MZONE")+Card(6030,"MZONE",1)+Card(65916,"SZONE")+@"
local watch=Effect.GlobalEffect()
watch:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
watch:SetCode(EVENT_TO_GRAVE)
watch:SetOperation(function(e,tp,eg)
    for tc in aux.Next(eg) do
        if tc:IsCode(65916) and tc:GetPreviousControler()==1 then
            returnedToOwner=tc:IsLocation(LOCATION_GRAVE) and tc:IsControler(1) and tc:GetOwner()==1
        end
    end
end)
Duel.RegisterEffect(watch,0)
",6029,65916,triggers:true,followUp:6030,check:"assert(returnedToOwner,'ownership must persist into the new graveyard')");
    }
    [Test] public static void Wings()
    {
        var b = Play(Card(65917,"HAND")+Card(6031,"DECK"),65917);
        Assert.AreEqual(6031,b.Players[0].Hand.Single().Code);
    }
    [Test] public static void Finale()
    {
        var b = Play(Card(85905,"GRAVE")+Card(6025,"GRAVE")+Card(6026,"GRAVE")+Card(6027,"GRAVE")+
            Card(6029,"GRAVE")+Card(6032,"GRAVE"),85905);
        Assert.AreEqual(5,b.Players[0].DeckCount);
        Assert.IsTrue(b.Players[0].SZone.Any(x => x?.Code == 85905));
        var mixed = Play(Card(85905,"GRAVE")+Card(6025,"GRAVE")+Card(6026,"GRAVE")+Card(6027,"GRAVE")+
            Card(6029,"GRAVE")+Card(6033,"GRAVE"),85905);
        Assert.AreEqual(4,mixed.Players[0].DeckCount);
        Assert.AreEqual(6033,mixed.Players[0].Extra.Single().Code);
        Assert.IsTrue(mixed.Players[0].SZone.Any(x => x?.Code == 85905));
    }
}
