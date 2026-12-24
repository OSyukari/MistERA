using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public static class OcgSuckingStatueChecks
{
    static readonly string Root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
    static readonly string Mod = Path.Combine(Root, "Mods", "OcgScriptsEra");
    static readonly string OcgMod = Path.Combine(Root, "Mods", "OcgScripts");

    static void WithCatalog(Action check)
    {
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "Generic.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "TournamentPool.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraSuckingStatue.json")));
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
EraGenderTable={[39840]=1,[39841]=1,[39842]=1,[59660]=1,[59661]=1,[59662]=1,[14558127]=1}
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

    static Func<OcgPrompt, OcgReply> Summon(uint code) => p =>
    {
        int i = p.Summonable.FindIndex(c => c.Code == code);
        Assert.GreaterOrEqual(i, 0, "Summon " + code);
        return p.Summon(i);
    };

    static Func<OcgPrompt, OcgReply> SpSummon(uint code) => p =>
    {
        int i = p.SpSummonable.FindIndex(c => c.Code == code);
        Assert.GreaterOrEqual(i, 0, "SpSummon " + code);
        return p.SpSummon(i);
    };

    static Func<OcgPrompt, OcgReply> Attack(uint code) => p =>
    {
        int i = p.Attackers.FindIndex(c => c.Card.Code == code);
        Assert.GreaterOrEqual(i, 0, "Attack " + code);
        return p.Attack(i);
    };

    static OcgReply ToBattle(OcgPrompt p) => p.BattlePhase();
    static OcgReply End(OcgPrompt p) => p.EndPhase();

    static OcgPlayerBoard[] Play(string setup, Func<OcgPrompt, OcgReply>[] commands,
        uint trigger = 0, uint[] triggers = null, uint pick = 0, uint[] picks = null, string[] notices = null, string verify = null,
        Action<OcgPrompt> final = null, bool yes = true, int optionIndex = 0, bool expectWin = false)
    {
        const string name = "sucking_statue_scenario.lua";
        var board = new OcgBoard();
        var received = new List<string>();
        WithCatalog(() =>
        {
            OcgLibrary.SetVirtualScript(name, Setup + setup + "\nDebug.ReloadFieldEnd()");
            try
            {
                using var duel = OcgDuel.Create(39840);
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
                                duel.Respond(p.Choose(Math.Min(optionIndex, p.Values.Count - 1)));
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
                        }
                        o += len;
                    }
                }
                if (expectWin)
                {
                    Assert.IsTrue(duel.Ended, "Expected duel to end by special victory");
                    if (notices != null)
                        CollectionAssert.AreEqual(notices, received, setup);
                    return;
                }
                Assert.Fail("No final prompt for " + setup + " after " + command + " commands");
            }
            finally { OcgLibrary.RemoveVirtualScript(name); }
        });
        return board.Players;
    }

    [Test]
    public static void GorgonSistersSearchCounterAndReviveWithRuins()
    {
        // Tenoo discards to search Ruins -> Ruins activates & searches Alee -> Alee SS from hand -> places Malignant Counter on opp + player counter -> Tenoo revives from GY
        var b = Play("h(39841) d(79595) d(39840) d(39842) m(14558127,0,1)",
            new[] { Activate(39841), Activate(79595), SpSummon(39840), Activate(39840), Activate(39841) },
            trigger: 39840, picks: new uint[] { 39840, 14558127 },
            verify: @"local opp=Duel.GetFieldCard(1,LOCATION_MZONE,0)
local me=Duel.GetFieldCard(0,LOCATION_MZONE,0)
assert(opp and opp:GetCounter(0x1e0b)>=1, 'opp='..tostring(opp and opp:GetCode())..' oppCt='..tostring(opp and opp:GetCounter(0x1e0b))..' meCt='..tostring(me and me:GetCounter(0x1e0b)))
assert(Duel.GetFlagEffectLabel(1,0x1e0b)>=1)");
        Assert.IsTrue(b[0].SZone[5]?.Code == 79595);
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 39840));
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 39841));
        Assert.IsTrue(b[0].Hand.Any(c => c.Code == 39842));
    }

    [Test]
    public static void DuuQuickFusesWitchAndRuinsZeroes3CounterMonster()
    {
        // Ruins on field, opp monster has 3 Malignant Counters -> ATK/DEF become 0, Duu fuses opp monster + self into Witch, Witch sets Trap from Deck
        var b = Play(@"
fz(79595) m(39842,0,0) ex(59660) d(99675)
local om=m(14558127,0,1)
om:EnableCounterPermit(0x1e0b,LOCATION_ONFIELD)
om:AddCounter(0x1e0b,3)",
            new[] { Activate(39842) }, trigger: 59660,
            verify: @"local w=Duel.GetFieldCard(0,LOCATION_MZONE,0)
assert(w and w:IsCode(59660))");
        Assert.IsTrue(b[1].Grave.Any(c => c.Code == 14558127));
        Assert.IsTrue(b[0].SZone.Any(c => c?.Code == 99675));
    }

    [Test]
    public static void WitchAndArchwitchBattleTriggersDrainAndNotices()
    {
        // Witch battles surviving Female with Malignant Counter -> triggers battle_female & recovers full original ATK (or half for non-Female)
        var b1 = Play(@"
m(59660,0,0)
local om=m(39842,0,1,POS_FACEUP_DEFENSE)
om:EnableCounterPermit(0x1e0b,LOCATION_ONFIELD)
om:AddCounter(0x1e0b,1)",
            new Func<OcgPrompt, OcgReply>[] { ToBattle, Attack(59660) },
            trigger: 59660,
            notices: new[] { "duel:59660:battle_female" });
        Assert.Greater(b1[0].LP, 8000);

        // Archwitch battles surviving Female with Malignant Counter -> triggers battle_female & permanently gains ATK
        Play(@"
m(59661,0,0) m(59660,1,0)
local om=m(39840,0,1,POS_FACEUP_DEFENSE)
om:EnableCounterPermit(0x1e0b,LOCATION_ONFIELD)
om:AddCounter(0x1e0b,1)",
            new Func<OcgPrompt, OcgReply>[] { ToBattle, Attack(59661) },
            triggers: new uint[] { 59660, 59661 },
            notices: new[] { "duel:59661:battle_female" },
            verify: @"local aw=Duel.GetFieldCard(0,LOCATION_MZONE,0)
assert(aw and aw:GetAttack()>=2800+300+1600)");
    }

    [Test]
    public static void TemptationLuresOpponentFemaleAndEmitsLureNotice()
    {
        var b = Play(@"
h(79597) d(39840) d(14558127,1)
Duel.RegisterFlagEffect(1,0x1e0b,0,0,1,1)",
            new[] { Activate(79597) },
            notices: new[] { "duel:79597:lure" },
            verify: @"local om=Duel.GetFieldCard(1,LOCATION_MZONE,0)
assert(om and om:IsCode(14558127) and om:GetCounter(0x1e0b)>=1)");
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 39840));
    }

    [Test]
    public static void CetoSetsTrapsAndPetrifyWinsAt10Counters()
    {
        Play(@"
m(59662,0,0) d(39840,0) d(39840,1)
Duel.RegisterFlagEffect(1,0x1e0b,0,0,1,10)",
            new Func<OcgPrompt, OcgReply>[] { End, End },
            notices: new[] { "duel:59662:petrify_win" },
            expectWin: true);
    }

    [Test]
    public static void ArtsDrawsExtraAndSightSummonsFromExtraDeck()
    {
        var b = Play(@"
h(79596) d(39840) d(39841) d(39842)
local om=m(14558127,0,1)
om:EnableCounterPermit(0x1e0b,LOCATION_ONFIELD)
om:AddCounter(0x1e0b,3)",
            new[] { Activate(79596) }, pick: 14558127,
            verify: @"local om=Duel.GetFieldCard(1,LOCATION_MZONE,0)
assert(om and om:GetCounter(0x1e0b)==4)");
        Assert.AreEqual(1, b[0].Hand.Count); // drew 2 (1+1), discarded 1

        var b2 = Play(@"
s(99678,0,0) ex(59660) d(39840,0) d(39840,1)
local om=m(14558127,0,1)
om:EnableCounterPermit(0x1e0b,LOCATION_ONFIELD)
om:AddCounter(0x1e0b,3)",
            new Func<OcgPrompt, OcgReply>[] { End },
            trigger: 99678, optionIndex: 0);
        Assert.IsTrue(b2[0].MZone.Any(c => c?.Code == 59660));
    }

    [Test]
    public static void SuckingStatuePresetPlayout()
    {
        WithCatalog(() =>
        {
            var deck = JObject.Parse(File.ReadAllText(Path.Combine(Mod, "Presets", "Decks", "ERAOCG", "EraSuckingStatue.json")));
            uint[] Read(string zone) => deck[zone].SelectMany(r => Enumerable.Repeat((uint)r["id"], (int)r["copies"])).ToArray();
            var main = Read("main");
            var extra = Read("extra");
            EraCatalogChecks.CheckPresetSize(main.Length, extra.Length, "EraSuckingStatue");
            CollectionAssert.IsSubsetOf(new uint[] { 39840, 39841, 39842, 79595, 79596, 79597, 99675, 99676, 99677, 99678 }, main);
            CollectionAssert.IsSubsetOf(new uint[] { 59660, 59661, 59662 }, extra);
            var ids = main.Concat(extra).Distinct().ToArray();
            foreach (uint id in ids) Assert.IsTrue(OcgDuelHost.Supports(id), id.ToString());
            using var host = new OcgDuelHost(39840, new[] { main, main.ToArray() }, new[] { extra, extra.ToArray() },
                0, true, true, genders: OcgDuelHost.GenderTable(ids, null));
            host.StageNotified += (key, seat, values) =>
            {
                if (key.StartsWith("duel:5966", StringComparison.Ordinal) || key.StartsWith("duel:79597:", StringComparison.Ordinal))
                    EraEventChecks.AssertDuelNotifyMatchesComPolarity(key,
                        values.Length > 0 ? values[0] : 0, values.Length > 4 ? values[4] : 0);
            };
            host.Level[0] = host.Level[1] = OcgBotLevel.Simple;
            for (int step = 0; step < 2500 && !host.Finished; step++) host.Step();
            Assert.IsNull(host.Error, host.Error);
            Assert.IsTrue(host.Finished, "EraSuckingStatue mirror duel did not finish");
        });
    }
}
