using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using NUnit.Framework;

public class OcgPaintingChecks
{
    static readonly string Root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
    static readonly string Mod = Path.Combine(Root, "Mods", "OcgScriptsEra");
    static readonly string OcgMod = Path.Combine(Root, "Mods", "OcgScripts");

    const string LegacySetup = @"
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

    static void PlayLegacy(string setup, uint action, string verify, string[] expected, bool twice = false, bool noSecond = false,
        int participant = 89631139)
    {
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraCrossSupport.json")));
        const string script = "painting_checks.lua";
        var errors = new List<string>();
        var notices = new List<string>();
        var args = new List<int>();
        void Capture(IntPtr handle, string text) => errors.Add(text);
        OcgLibrary.ScriptError += Capture;
        OcgLibrary.SetVirtualScript(script, LegacySetup + setup + "\nDebug.ReloadFieldEnd()");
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
        PlayLegacy(@"painting=add(79702,LOCATION_HAND)
body=add(89631139,LOCATION_GRAVE,1)",79702,@"
assert(painting:IsLocation(LOCATION_MZONE) and painting:IsCode(79702) and painting:IsCode(89631139))
assert(painting:GetAttack()==1900 and painting:GetLevel()==5 and painting:IsAttribute(ATTRIBUTE_WATER))
assert(Era.OriginOwner(painting)==1 and Era.OriginCode(painting)==89631139)
assert(body:IsLocation(LOCATION_SZONE) and body:IsControler(1) and Era.IsSeedbed(body))",
            new[]{"duel:79702:painting_capture:300"});
    }

    [Test] public static void SlimePaintingCanCaptureFemaleTrap()
    {
        PlayLegacy(@"EraGenderTable[99710]=1
painting=add(79702,LOCATION_HAND)
body=add(99710,LOCATION_GRAVE)",79702,@"
assert(painting:IsCode(99710) and Era.OriginCode(painting)==99710)
assert(body:IsLocation(LOCATION_SZONE) and Era.IsSeedbed(body))",
            new[]{"duel:79702:painting_capture:300"},participant:99710);
    }

    [Test] public static void SlimePaintingSpendsSeedbedToDestroy()
    {
        PlayLegacy(@"painting=add(79702,LOCATION_HAND)
body=add(89631139,LOCATION_GRAVE)
back=add(79920,LOCATION_SZONE,1,POS_FACEDOWN)",79702,@"
assert(body:IsLocation(LOCATION_GRAVE) and body:IsReason(REASON_EFFECT))
assert(back:IsLocation(LOCATION_GRAVE) and back:IsReason(REASON_DESTROY))",
            new[]{"duel:79702:painting_capture:300"},twice:true);
    }

    [Test] public static void PrincessCapturesButCannotSearchAnimatingPainting()
    {
        PlayLegacy(@"painting=add(99710,LOCATION_SZONE,0,POS_FACEDOWN)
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
        PlayLegacy(@"painting=add(99710,LOCATION_SZONE,0,POS_FACEDOWN)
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
        PlayLegacy(@"suit=add(79920,LOCATION_HAND)
body=add(89631139,LOCATION_MZONE,1)",79920,"assert(suit:GetEquipTarget()==body)",
            new[]{"duel:79920:suit_equip:150"});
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
        PlayLegacy(Reaction+"tag(body,SET_DOT_ALC)",79702,"assert(body:GetAttack()==3500)",Array.Empty<string>());
    }

    [Test] public static void SuitPlacesDepletedMonsterInOwnersBackRow()
    {
        PlayLegacy(Reaction+@"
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
        PlayLegacy(@"body=add(89631139,LOCATION_MZONE)
tag(body,SET_TENTACLE)
suit=add(79920,LOCATION_GRAVE)
local summoned=add(46986414,LOCATION_HAND,1)
local summon=Effect.CreateEffect(body)
summon:SetType(EFFECT_TYPE_IGNITION)
summon:SetRange(LOCATION_MZONE)
summon:SetOperation(function() Duel.SpecialSummon(summoned,0,1,1,false,false,POS_FACEUP_ATTACK) end)
body:RegisterEffect(summon)",89631139,"assert(suit:GetEquipTarget()==body)",new[]{"duel:79920:suit_display:100"});
    }

    // --- EraPainting pack (11 remaining cards + 199711 token) ---

    static void WithCatalog(Action check)
    {
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "Generic.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "OCGStaples.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "Artmage.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraSlaveTokens.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraCrossSupport.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraPainting.json")));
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
EraGenderTable={[39880]=1,[79705]=1,[14558127]=1,[97268402]=1,[34541940]=1}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function m(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_MZONE,seq or 0,pos or POS_FACEUP_ATTACK,true) end
local function fz(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,5,POS_FACEUP,true) end
local function s(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,seq or 0,pos or POS_FACEDOWN,true) end
local function g(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_GRAVE,0,POS_FACEUP,true) end
local function d(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_DECK,0,POS_FACEDOWN) end
local function h(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_HAND,0,POS_FACEUP) end
local function ex(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_EXTRA,0,POS_FACEDOWN) end
";

    static Func<OcgPrompt, OcgReply> Activate(uint code) => p =>
    {
        int i = p.Activatable.FindIndex(a => a.Card.Code == code);
        Assert.GreaterOrEqual(i, 0, "Activation " + code);
        return p.Activate(i);
    };

    static Func<OcgPrompt, OcgReply> SpSummon(uint code) => p =>
    {
        int i = p.SpSummonable.FindIndex(c => c.Code == code);
        Assert.GreaterOrEqual(i, 0, "SpSummon " + code);
        return p.SpSummon(i);
    };

    static OcgReply EndTurn(OcgPrompt p) => p.EndPhase();

    static OcgPlayerBoard[] Play(string setup, Func<OcgPrompt, OcgReply>[] commands,
        uint trigger = 0, uint[] triggers = null, uint pick = 0, uint[] picks = null, string[] notices = null,
        string verify = null, Action<OcgPrompt> final = null, bool yes = true, int optionIndex = 0)
    {
        const string name = "painting_scenario.lua";
        var board = new OcgBoard();
        var received = new List<string>();
        WithCatalog(() =>
        {
            OcgLibrary.SetVirtualScript(name, Setup + setup + "\nDebug.ReloadFieldEnd()");
            try
            {
                using var duel = OcgDuel.Create(79700);
                Assert.IsTrue(duel.LoadScript(name), setup);
                duel.Start();
                var p = new OcgPrompt();
                var values = new List<int>();
                int command = 0;
                int pickIndex = 0;
                for (int step = 0; step < 500 && !duel.Ended; step++)
                {
                    duel.Process();
                    for (int o = 0; o < duel.Length;)
                    {
                        byte msg = duel.Buffer[o];
                        int len = OcgMsg.Length(duel.Buffer, o);
                        Assert.Greater(len, 0);
                        if (msg == OcgMsg.StageNotify)
                        {
                            string key = OcgStage.ReadNotify(duel.Buffer, o, out int seat, values);
                            if (key.StartsWith("duel:", StringComparison.Ordinal))
                            {
                                int doer = values.Count > 0 ? values[0] : 0;
                                int recv = values.Count > 4 ? values[4] : 0;
                                EraEventChecks.AssertDuelNotifyMatchesComPolarity(key, doer, recv);
                                received.Add(key);
                            }
                        }
                        else if (OcgPrompt.IsPrompt(msg))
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
                                    if (notices != null)
                                        CollectionAssert.AreEqual(notices, received, setup);
                                    return;
                                }
                                duel.Respond(commands[command++](p));
                            }
                            else if (p.Kind == OcgPromptKind.SelectChain)
                            {
                                int f = p.Activatable.FindIndex(a => a.Forced);
                                if (f >= 0) duel.Respond(p.Chain(f));
                                else if (command > 0 && triggers != null && p.Activatable.Exists(a => Array.IndexOf(triggers, a.Card.Code) >= 0))
                                    duel.Respond(p.Chain(p.Activatable.FindIndex(a => Array.IndexOf(triggers, a.Card.Code) >= 0)));
                                else if (command > 0 && trigger != 0 && p.Activatable.Exists(a => a.Card.Code == trigger))
                                    duel.Respond(p.Chain(p.Activatable.FindIndex(a => a.Card.Code == trigger)));
                                else duel.Respond(p.Pass());
                            }
                            else if (p.Kind == OcgPromptKind.YesNo || p.Kind == OcgPromptKind.EffectYesNo)
                                duel.Respond(yes ? p.Yes() : p.No());
                            else if (p.Kind == OcgPromptKind.Option)
                                duel.Respond(p.Choose(Math.Min(optionIndex, Math.Max(0, p.Values.Count - 1))));
                            else if (p.Kind == OcgPromptKind.SelectCard && picks != null && pickIndex < picks.Length)
                            {
                                uint want = picks[pickIndex];
                                int idx = p.Cards.FindIndex(c => c.Card.Code == want);
                                if (idx >= 0) { pickIndex++; duel.Respond(p.Select(new[] { idx })); }
                                else duel.Respond(OcgSimpleBot.Choose(p, 0, 0, null));
                            }
                            else if (p.Kind == OcgPromptKind.SelectCard && pick != 0 && p.Cards.Exists(c => c.Card.Code == pick))
                                duel.Respond(p.Select(new[] { p.Cards.FindIndex(c => c.Card.Code == pick) }));
                            else duel.Respond(OcgSimpleBot.Choose(p, 0, 0, null));
                            break;
                        }
                        o += len;
                    }
                }
                Assert.Fail("No final prompt for " + setup + " after " + command + " commands");
            }
            finally
            {
                OcgLibrary.RemoveVirtualScript(name);
            }
        });
        return board.Players;
    }

    [Test]
    public void CatalogAndPresetDeckAreValid()
    {
        EraCatalogChecks.CheckPresetSize(40, 6, "EraPainting");
        int[] expected = { 39880, 59710, 59711, 79700, 79701, 79702, 79703, 79704, 79705, 79710, 79711, 99710, 99711, 199711 };
        foreach (int id in expected)
            Assert.IsTrue(MistEra.Duels.DuelCatalog.Current.AllCards.Any(c => c.id == id), "Missing catalog card " + id);
    }

    [Test]
    public void MaestroSearchesAndSummonsFromSZone()
    {
        var p = Play(@"
h(39880)
d(79700)
s(39880,0,0,POS_FACEUP)
", new[] { Activate(39880), Activate(39880) }, pick: 79700);
        Assert.IsTrue(p[0].Hand.Any(c => c.Code == 79700), "Maestro ① should search 79700");
        Assert.IsTrue(p[0].MZone.Any(c => c != null && c.Code == 39880), "Maestro ② should Special Summon from SZone");
    }

    [Test]
    public void MuseumPaysOppLpExcavatesAndBoostsAtk()
    {
        var p = Play(@"
h(79700)
d(79701); d(79703); d(14558127); d(97268402); d(24224830)
m(39880,0)
g(14558127); g(97268402,1)
", new[] { Activate(79700) }, picks: new uint[] { 79701 });
        Assert.AreEqual(7200, p[1].LP, "Opponent should pay 800 LP");
        Assert.IsNotNull(p[0].SZone[5], "Museum should be in Field Zone");
        Assert.IsTrue(p[0].Hand.Any(c => c.Code == 79701), "Museum should add excavated Painting card");
        var maestro = p[0].MZone.First(c => c != null && c.Code == 39880);
        Assert.AreEqual(1900, maestro.Attack, "Museum ② should grant +400 ATK for 2 distinct female cards in GYs");
    }

    [Test]
    public void GoblinHordeSummonsFromGyAndEquipsFemale()
    {
        var p = Play(@"
fz(79700)
g(79701)
m(14558127,0,1)
", new[] { Activate(79701), Activate(79701) },
            pick: 14558127,
            notices: new[] { "duel:79701:painting_capture" });
        Assert.IsTrue(p[0].MZone.Any(c => c != null && c.Code == 79701), "79701 should SS from GY");
        Assert.IsTrue(p[0].SZone.Any(c => c != null && c.Code == 14558127), "14558127 should be equipped to 79701");
    }

    [Test]
    public void BanquetSearchesAndStealsFemale()
    {
        var p = Play(@"
h(79703)
d(79701)
d(14558127,1)
", new[] { Activate(79703), Activate(79703) },
            picks: new uint[] { 79701, 14558127, 79703, 14558127 },
            notices: new[] { "duel:79703:banquet_capture" });
        Assert.IsTrue(p[0].Hand.Any(c => c.Code == 79701), "79703 ① should search 79701");
        Assert.IsTrue(p[0].MZone.Any(c => c != null && c.Code == 14558127), "79703 ② should take control of 14558127");
    }

    [Test]
    public void DemonBeastHordeEquipsAndGainsAtk()
    {
        var p = Play(@"
h(79704)
g(39880)
", new[] { Activate(79704) },
            pick: 39880,
            notices: new[] { "duel:79704:painting_capture" });
        var beast = p[0].MZone.FirstOrDefault(c => c != null && c.Code == 79704);
        Assert.IsNotNull(beast, "79704 should be in MZone");
        Assert.AreEqual(1500, beast.Attack, "79704 should gain equipped female ATK (1500)");
        Assert.IsTrue(p[0].SZone.Any(c => c != null && c.Code == 39880), "39880 should be equipped in SZone");
    }

    [Test]
    public void FinmelSummonsRepaintsToSlaveTokenAndFuses()
    {
        var p = Play(@"
h(79705)
s(14558127,0,1,POS_FACEUP)
", new[] { Activate(79705), Activate(79705) },
            pick: 14558127,
            notices: new[] { "duel:79705:summon", "duel:79705:repaint" });
        Assert.IsTrue(p[0].MZone.Any(c => c != null && c.Code == 79705), "79705 should SS self");
        Assert.IsTrue(p[1].SZone.Any(c => c != null && c.Code == 100053), "Zombie female 14558127 should become Slave Token 100053 in SZone");
    }

    [Test]
    public void OvercoatPlacesAndGyFusesCompositePainting()
    {
        var p = Play(@"
h(79710)
m(39880,0)
d(79701)
g(79703)
g(14558127,1)
ex(59710)
", new[] { Activate(79710), Activate(79710) },
            picks: new uint[] { 39880, 79701, 79703, 14558127, 59710 },
            notices: new[] { "duel:59710:paint_over" });
        Assert.IsTrue(p[0].SZone.Any(c => c != null && c.Code == 79701), "79710 ① should place 79701 face-up in SZone");
        Assert.IsTrue(p[0].MZone.Any(c => c != null && c.Code == 59710), "79710 ② should Fusion Summon 59710");
        Assert.IsTrue(p[0].Removed.Any(c => c.Code == 79710), "79710 should be banished");
    }

    [Test]
    public void PrincessKnightSynchroEquipsAndRecovers()
    {
        var p = Play(@"
m(39880,0)
h(79704)
g(97268402)
ex(59711)
d(14558127,1)
g(79710)
", new[] { Activate(79704), SpSummon(59711), EndTurn },
            triggers: new uint[] { 59711 },
            picks: new uint[] { 97268402, 14558127, 79710 },
            notices: new[] { "duel:79704:painting_capture", "duel:59711:capture" });
        Assert.IsTrue(p[0].MZone.Any(c => c != null && c.Code == 59711), "59711 should be Synchro Summoned");
        Assert.IsTrue(p[0].SZone.Any(c => c != null && c.Code == 14558127), "59711 ① should equip female from Deck");
        Assert.IsTrue(p[0].Hand.Any(c => c.Code == 79710), "59711 ③ should recover Painting card in End Phase");
    }

    [Test]
    public void PlagiarismStealsMatchingArchetypeSpell()
    {
        var p = Play(@"
h(79704)
g(34541940,1)
h(79711)
d(1122030,1)
", new[] { Activate(79704), Activate(79711) },
            picks: new uint[] { 34541940, 79704, 1122030 },
            notices: new[] { "duel:79704:painting_capture" });
        Assert.IsTrue(p[0].Hand.Any(c => c.Code == 1122030), "79711 should steal opponent's Artmage Spell matching copied Finmel's archetype");
    }

    [Test]
    public void SwitcherooNegatesStealsAndGivesForgedPainting()
    {
        var p = Play(@"
math.random=function() return 1 end
m(39880,0)
s(99711,0,0,POS_FACEDOWN)
h(79700,1)
", new[] { EndTurn, Activate(79700) },
            trigger: 99711,
            optionIndex: 0);
        Assert.IsTrue(p[0].Hand.Any(c => c.Code == 79700), "99711 should steal opponent's activated card to player's hand");
        Assert.IsTrue(p[1].Hand.Any(c => c.Code == 199711), "99711 should generate Forged Painting 199711 in opponent's hand");
    }
}
