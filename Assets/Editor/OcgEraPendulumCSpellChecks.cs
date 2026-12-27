using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using NUnit.Framework;

public static class OcgEraPendulumCSpellChecks
{
    static readonly string Root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
    static readonly string Mod = Path.Combine(Root, "Mods", "OcgScriptsEra");
    const uint DescActivateCSpell = 1168;

    static void WithCatalog(Action check)
    {
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        foreach (string module in new[]
        {
            "EraAbyssActor", "EraClimaxMagic", "EraEcM", "EraMindControl",
            "EraPredictionPrincess", "EraSecretBee", "EraSolfachord", "EraVaalmonica"
        })
        {
            string path = Path.Combine(Mod, "Cards", "ERAOCG_nsfw", module + ".json");
            if (File.Exists(path))
                OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(path));
        }
        var errors = new List<string>();
        void Error(IntPtr _, string message) => errors.Add(message);
        OcgLibrary.ScriptError += Error;
        try { check(); }
        finally
        {
            OcgLibrary.ScriptError -= Error;
            Assert.IsEmpty(errors, string.Join("\n", errors));
        }
    }

    const string Setup = @"
EraGenderTable={[39643]=1,[59643]=1,[23093373]=1,[39830]=1,[39831]=1,[39832]=1,[39833]=1,[39860]=1,[39861]=1,[39862]=1,[39873]=1,[59690]=1,[59691]=1}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function m(id,seq,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_MZONE,seq or 0,POS_FACEUP_ATTACK,true) end
local function pz(id,seq,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_PZONE,seq or 0,POS_FACEUP,true) end
local function st(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,seq or 1,pos or POS_FACEDOWN,true) end
local function g(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_GRAVE,0,POS_FACEUP,true) end
local function d(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_DECK,0,POS_FACEDOWN) end
local function h(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_HAND,0,POS_FACEUP) end
local function ex(id,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_EXTRA,0,pos or POS_FACEUP,true) end
";

    static Func<OcgPrompt, OcgReply> ActivateDesc(uint code, uint desc) => p =>
    {
        int i = p.Activatable.FindIndex(a => a.Card.Code == code && a.Description == desc);
        Assert.GreaterOrEqual(i, 0, $"Activation {code} with desc {desc} not found");
        return p.Activate(i);
    };

    static Func<OcgPrompt, OcgReply> Activate(uint code) => p =>
    {
        int i = p.Activatable.FindIndex(a => a.Card.Code == code);
        Assert.GreaterOrEqual(i, 0, $"Activation {code} not found");
        return p.Activate(i);
    };

    static OcgPlayerBoard[] Play(string setup, Func<OcgPrompt, OcgReply>[] commands,
        uint chainTrigger = 0, uint pick = 0, Action<OcgPrompt> onChain = null, string verify = null, Action<OcgPrompt> final = null)
    {
        const string name = "era_pend_cspell_scenario.lua";
        var board = new OcgBoard();
        WithCatalog(() =>
        {
            OcgLibrary.SetVirtualScript(name, Setup + setup + "\nDebug.ReloadFieldEnd()");
            try
            {
                using var duel = OcgDuel.Create(59691);
                Assert.IsTrue(duel.LoadScript(name), setup);
                duel.Start();
                var p = new OcgPrompt();
                int command = 0;
                for (int step = 0; step < 300 && !duel.Ended; step++)
                {
                    duel.Process();
                    for (int o = 0; o < duel.Length;)
                    {
                        byte msg = duel.Buffer[o];
                        int len = OcgMsg.Length(duel.Buffer, o);
                        Assert.Greater(len, 0);
                        if (OcgPrompt.IsPrompt(msg))
                        {
                            p.Parse(duel.Buffer, o);
                            if (p.Kind == OcgPromptKind.IdleCommand || p.Kind == OcgPromptKind.BattleCommand)
                            {
                                if (command == commands.Length)
                                {
                                    final?.Invoke(p);
                                    if (verify != null)
                                    {
                                        OcgLibrary.SetVirtualScript(name, verify);
                                        Assert.IsTrue(duel.LoadScript(name), verify);
                                    }
                                    board.Read(duel, true);
                                    return;
                                }
                                duel.Respond(commands[command++](p));
                            }
                            else if (p.Kind == OcgPromptKind.SelectChain)
                            {
                                onChain?.Invoke(p);
                                int idx = command > 0 && chainTrigger != 0
                                    ? p.Activatable.FindIndex(a => a.Card.Code == chainTrigger)
                                    : -1;
                                duel.Respond(idx >= 0 ? p.Chain(idx) : p.Pass());
                            }
                            else if (p.Kind == OcgPromptKind.SelectCard && pick != 0 && p.Cards.Exists(c => c.Card.Code == pick))
                            {
                                duel.Respond(p.Select(new[] { p.Cards.FindIndex(c => c.Card.Code == pick) }));
                            }
                            else
                            {
                                duel.Respond(OcgSimpleBot.Choose(p, 0, 0, null));
                            }
                        }
                        o += len;
                    }
                }
                Assert.Fail("No final prompt for scenario");
            }
            finally { OcgLibrary.RemoveVirtualScript(name); }
        });
        return board.Players;
    }

    [Test]
    public static void ThirdEraPendulumActivatesAsContinuousSpellWhenPZonesFull()
    {
        // Both P-Zones occupied (39860, 39861); 3rd ERA Pendulum (39862) activates as Continuous Spell in SZone
        // and its P-effect (pay 800 LP, search Climax Magic card) works from that non-PZone SZone slot.
        var players = Play(@"
pz(39860,0)
pz(39861,1)
h(39862)
d(39863)
", new[]
        {
            ActivateDesc(39862, DescActivateCSpell),
            Activate(39862),
        }, verify: @"
local tc=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_SZONE,0,nil,39862)
assert(tc~=nil, '39862 should be in SZONE')
assert(not tc:IsLocation(LOCATION_PZONE), '39862 should not be in PZONE')
assert(tc:IsType(TYPE_SPELL) and tc:IsType(TYPE_CONTINUOUS), '39862 should be Continuous Spell')
assert(not tc:IsType(TYPE_PENDULUM), '39862 current type should be Continuous Spell, not Pendulum')
assert(tc:IsOriginalType(TYPE_PENDULUM), '39862 original type should remain Pendulum')
");
        Assert.AreEqual(7200, players[0].LP);
        Assert.IsTrue(players[0].Hand.Any(c => c.Code == 39863), "Climax Magic Marka should be searched by 39862 from SZone");
    }

    [Test]
    public static void SolemnJudgmentNegatesContinuousSpellPendulumActivationAndSendsToGY()
    {
        // Solemn Judgment (41420027) chains to 39862 Continuous Spell activation, negates it,
        // and because STATUS_ACTIVATE_DISABLED is set, sends 39862 to GY (NOT Extra Deck).
        var players = Play(@"
pz(39860,0)
pz(39861,1)
h(39862)
st(41420027,2,1,POS_FACEDOWN)
", new[]
        {
            ActivateDesc(39862, DescActivateCSpell),
        }, chainTrigger: 41420027);

        Assert.AreEqual(4000, players[1].LP, "Opponent should have paid half LP for Solemn Judgment");
        Assert.IsTrue(players[0].Grave.Any(c => c.Code == 39862), "Negated activation must go to GY");
        Assert.IsFalse(players[0].Extra.Any(c => c.Code == 39862), "Negated activation must NOT go to Extra Deck");
    }

    [Test]
    public static void SolemnStrikeCannotNegateContinuousSpellPendulumActivation()
    {
        // Solemn Strike (40605147) only negates monster effects / Special Summons,
        // so it must NOT be offered on chain against Continuous Spell Pendulum activation.
        bool strikeOffered = false;
        var players = Play(@"
pz(39860,0)
pz(39861,1)
h(39862)
st(40605147,2,1,POS_FACEDOWN)
", new[]
        {
            ActivateDesc(39862, DescActivateCSpell),
        }, onChain: p =>
        {
            if (p.Activatable.Any(a => a.Card.Code == 40605147))
                strikeOffered = true;
        });

        Assert.IsFalse(strikeOffered, "Solemn Strike must not chain to Continuous Spell activation");
        Assert.IsTrue(players[0].SZone.Any(c => c != null && c.Code == 39862), "39862 should resolve into SZone");
    }

    [Test]
    public static void AntiSpellFragranceBlocksContinuousSpellPendulumActivation()
    {
        // A Spell-activation lock (EFFECT_CANNOT_ACTIVATE blocking EFFECT_TYPE_ACTIVATE + TYPE_SPELL,
        // matching Anti-Spell Fragrance / Secret Village of the Spellcasters) must block activating
        // an ERA Pendulum as a Continuous Spell from hand.
        Play(@"
pz(39860,0)
pz(39861,1)
h(39862)
local lock=Effect.GlobalEffect()
lock:SetType(EFFECT_TYPE_FIELD)
lock:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
lock:SetCode(EFFECT_CANNOT_ACTIVATE)
lock:SetTargetRange(1,0)
lock:SetValue(function(e,re,tp) return re:IsHasType(EFFECT_TYPE_ACTIVATE) and re:IsActiveType(TYPE_SPELL) end)
Duel.RegisterEffect(lock,0)
", Array.Empty<Func<OcgPrompt, OcgReply>>(), final: p =>
        {
            Assert.IsFalse(p.Activatable.Any(a => a.Card.Code == 39862 && a.Description == DescActivateCSpell),
                "Spell-activation lock must block Continuous Spell Pendulum activation from hand");
        });
    }

    [Test]
    public static void DestroyedContinuousSpellPendulumGoesFaceUpToExtraDeck()
    {
        // Once resolved in SZone, destroying the ERA Pendulum with MST (5318639) sends it face-up to Extra Deck.
        var players = Play(@"
pz(39860,0)
pz(39861,1)
h(39862)
h(5318639)
", new[]
        {
            ActivateDesc(39862, DescActivateCSpell),
            Activate(5318639),
        }, pick: 39862, verify: @"
local exg=Duel.GetMatchingGroup(function(c) return c:IsCode(39862) and c:IsFaceup() end,0,LOCATION_EXTRA,0,nil)
assert(#exg==1, '39862 destroyed in SZone should go face-up to Extra Deck')
");
        Assert.IsFalse(players[0].Grave.Any(c => c.Code == 39862));
    }

    [Test]
    public static void GroupBEraPendulumsWorkInNonPZoneSZone()
    {
        // Test Group B cards (Vaalmonica 39643 + Cerimonia 79626, Solfachord 39830, EcM 59691) in non-PZone SZone.
        var players = Play(@"
pz(39860,0)
pz(39861,1)
h(39643)
h(79626)
h(39830)
d(79860)
", new[]
        {
            ActivateDesc(39643, DescActivateCSpell),
            Activate(79626),
            ActivateDesc(39830, DescActivateCSpell),
            Activate(39830),
        }, verify: @"
local v=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_SZONE,0,nil,39643)
assert(v~=nil and not v:IsLocation(LOCATION_PZONE), '39643 should be in non-PZone SZone')
assert(v:GetCounter(0x6a)>=2, '39643 in SZone should gain Resonance Counters from 79626 + LP change, got '..v:GetCounter(0x6a))
");
        Assert.IsTrue(players[0].Hand.Any(c => c.Code == 79860), "39830 in SZone should search Solfachord S/T 79860");
        Assert.IsTrue(players[0].Extra.Any(c => c.Code == 39830), "39830 should send itself to Extra Deck");
    }

    [Test]
    public static void EraCardEffectSummonsFaceUpExtraPendulumToMainMonsterZoneWhenEmzOccupied()
    {
        // With EMZ (seq 5) occupied by a non-Link monster and no Link Arrows, ERA card effects
        // (Solfachord 39830, Secret Bee 39721) must still Special Summon face-up Extra Deck Pendulums
        // into open Main Monster Zones via EFFECT_ERA_FREE_EX_ZONE.
        var players = Play(@"
m(39832,5)
m(39830,0)
st(39721,2,0,POS_FACEUP)
ex(39833,0,POS_FACEUP)
ex(39722,0,POS_FACEUP)
", new[]
        {
            Activate(39830),
            Activate(39721),
        }, verify: @"
local fancia=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_MZONE,0,nil,39833)
assert(fancia~=nil and fancia:GetSequence()<5, '39833 should summon into a Main Monster Zone when EMZ is occupied')
local bee=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_MZONE,0,nil,39722)
assert(bee~=nil and bee:GetSequence()<5, '39722 should summon into a Main Monster Zone when EMZ is occupied')
assert(not fancia:IsHasEffect(EFFECT_ERA_FREE_EX_ZONE), 'Transient EFFECT_ERA_FREE_EX_ZONE must be cleared after summon')
assert(not bee:IsHasEffect(EFFECT_ERA_FREE_EX_ZONE), 'Transient EFFECT_ERA_FREE_EX_ZONE must be cleared after summon')
");
        Assert.IsTrue(players[0].MZone.Take(5).Any(c => c != null && c.Code == 39833));
        Assert.IsTrue(players[0].MZone.Take(5).Any(c => c != null && c.Code == 39722));
    }

    [Test]
    public static void StandardPendulumSummonAndLinkStillRequireEmzOrLinkedZone()
    {
        // With EMZ (seq 5) occupied and no Link Arrows:
        // 1) A regular Pendulum Summon from face-up Extra Deck must still be blocked (strict MR5).
        // 2) Standard Duel.GetLocationCountFromEx returns 0 for face-up Extra Pendulum, while
        //    Era.GetLocationCountFromExFree returns > 0.
        // 3) Link Monsters (e.g. 65741786 I:P Masquerena) must still return 0 even under Era.GetLocationCountFromExFree.
        Play(@"
m(39832,5)
pz(39830,0)
pz(39835,1)
ex(39833,0,POS_FACEUP)
ex(65741786,0,POS_FACEDOWN)
", Array.Empty<Func<OcgPrompt, OcgReply>>(), verify: @"
local pend=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_EXTRA,0,nil,39833)
assert(pend~=nil and pend:IsFaceup(), '39833 should remain face-up in Extra Deck')
assert(Duel.GetLocationCountFromEx(0,0,nil,pend)==0, 'Standard MR5 GetLocationCountFromEx must be 0 when EMZ is occupied')
assert(Era.GetLocationCountFromExFree(0,0,nil,pend)>0, 'Era.GetLocationCountFromExFree must allow MMZs for face-up Extra Pendulum')
assert(not pend:IsHasEffect(EFFECT_ERA_FREE_EX_ZONE), 'GetLocationCountFromExFree must not leak EFFECT_ERA_FREE_EX_ZONE')
local link=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_EXTRA,0,nil,65741786)
assert(link~=nil and link:IsType(TYPE_LINK), '65741786 should be a Link Monster in Extra Deck')
assert(Era.GetLocationCountFromExFree(0,0,nil,link)==0, 'Link Monster must still require EMZ/linked zone')
", final: p =>
        {
            Assert.IsFalse(p.SpSummonable.Any(c => c.Code == 39830 || c.Code == 39835 || c.Code == 39833),
                "Regular Pendulum Summon from face-up Extra Deck must remain blocked when EMZ is occupied");
        });
    }
}
