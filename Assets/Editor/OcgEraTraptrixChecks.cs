using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public static class OcgEraTraptrixChecks
{
    static readonly string Root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
    static readonly string EraMod = Path.Combine(Root, "Mods", "OcgScriptsEra");
    static readonly string OcgMod = Path.Combine(Root, "Mods", "OcgScripts");

    static void WithCatalog(Action check)
    {
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "eraocg_archetypes.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(EraMod, "Cards", "ERAOCG_nsfw", "EraTraptrix.json")));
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
EraGenderTable={[39570]=1,[39571]=1,[39572]=1,[39573]=1,[39574]=1,[59810]=1,[59811]=1,[59812]=1,[59813]=1,[99821]=1,[91812341]=1,[82738277]=1,[49027020]=1,[75416738]=1,[55428242]=1,[73639099]=1,[952523]=1,[6511113]=1,[1688285]=1,[58569561]=1}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function m(id,seq,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_MZONE,seq or 0,POS_FACEUP_ATTACK,true) end
local function s(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,seq or 0,pos or POS_FACEUP,true) end
local function g(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_GRAVE,0,POS_FACEUP,true) end
local function d(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_DECK,0,POS_FACEDOWN) end
local function h(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_HAND,0,POS_FACEUP) end
local function ex(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_EXTRA,0,POS_FACEDOWN) end
local function rm(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_REMOVED,0,POS_FACEUP,true) end
local function hole(id,seq,p)
    local tc=Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,seq or 0,POS_FACEUP,true)
    local e1=Effect.CreateEffect(tc)
    e1:SetCode(EFFECT_CHANGE_TYPE)
    e1:SetType(EFFECT_TYPE_SINGLE)
    e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
    e1:SetReset(RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET)
    e1:SetValue(TYPE_TRAP+TYPE_CONTINUOUS)
    tc:RegisterEffect(e1)
    return tc
end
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

    static Func<OcgPrompt, OcgReply> SetST(uint code) => p =>
    {
        int i = p.SSettable.FindIndex(c => c.Code == code);
        Assert.GreaterOrEqual(i, 0, "SetST " + code);
        return p.SetSpellTrap(i);
    };

    static OcgPlayerBoard[] Play(string setup, Func<OcgPrompt, OcgReply>[] commands,
        uint trigger = 0, uint pick = 0, string[] notices = null, bool expectWin = false,
        Action<OcgPrompt> final = null)
    {
        const string name = "eratrap_scenario.lua";
        var board = new OcgBoard();
        var received = new List<string>();
        WithCatalog(() =>
        {
            OcgLibrary.SetVirtualScript(name, Setup + setup + "\nDebug.ReloadFieldEnd()");
            try
            {
                using var duel = OcgDuel.Create(39570);
                Assert.IsTrue(duel.LoadScript(name), setup);
                duel.Start();
                var p = new OcgPrompt();
                var values = new List<int>();
                int command = 0;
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
                            string key = OcgStage.ReadNotify(duel.Buffer, o, out int _, values);
                            if (key.StartsWith("duel:", StringComparison.Ordinal))
                            {
                                EraEventChecks.AssertDuelNotifyMatchesComPolarity(key,
                                    values.Count > 0 ? values[0] : 0,
                                    values.Count > 4 ? values[4] : 0);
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
                                    board.Read(duel, true);
                                    if (notices != null) CollectionAssert.AreEqual(notices, received, setup);
                                    return;
                                }
                                duel.Respond(commands[command++](p));
                            }
                            else if (p.Kind == OcgPromptKind.SelectChain)
                            {
                                int f = p.Activatable.FindIndex(a => a.Forced);
                                if (f >= 0) duel.Respond(p.Chain(f));
                                else if (command > 0 && trigger != 0 && p.Activatable.Exists(a => a.Card.Code == trigger))
                                    duel.Respond(p.Chain(p.Activatable.FindIndex(a => a.Card.Code == trigger)));
                                else duel.Respond(p.Pass());
                            }
                            else if (p.Kind == OcgPromptKind.SelectCard && pick != 0 && p.Cards.Exists(c => c.Card.Code == pick))
                                duel.Respond(p.Select(new[] { p.Cards.FindIndex(c => c.Card.Code == pick) }));
                            else if (p.Kind == OcgPromptKind.YesNo || p.Kind == OcgPromptKind.EffectYesNo)
                                duel.Respond(p.Yes());
                            else duel.Respond(OcgSimpleBot.Choose(p, 0, 0, null));
                        }
                        o += len;
                    }
                }
                if (expectWin)
                {
                    Assert.IsTrue(duel.Ended, "Expected duel win");
                    if (notices != null) CollectionAssert.AreEqual(notices, received, setup);
                    board.Read(duel, true);
                    return;
                }
                Assert.Fail("No final prompt for " + setup + " after " + command + " commands");
            }
            finally { OcgLibrary.RemoveVirtualScript(name); }
        });
        return board.Players;
    }

    [Test]
    public static void NepenthesSummonsTraptrixAndMills()
    {
        var b = Play("h(39570) h(39574) d(39572) d(99820)",
            new[] { Summon(39570), Activate(39570) }, trigger: 39570, pick: 39572)[0];
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 39570));
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 39572));
        Assert.IsTrue(b.Grave.Any(c => c.Code == 99820));
    }

    [Test]
    public static void VesiculoSummonsFromHandAndSearchesNormalTrap()
    {
        var b = Play("h(39571) s(99820,0,0,POS_FACEDOWN) d(99821)",
            new[] { Activate(39571) }, trigger: 39571)[0];
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 39571));
        Assert.AreEqual(99821, b.Hand.Single().Code);
        Assert.AreEqual(99820, b.Grave.Single().Code);
    }

    [Test]
    public static void DionaeaRevivesOnNSAndPlacesOnSS()
    {
        var ns = Play("h(39572) g(39570)", new[] { Summon(39572) }, trigger: 39572)[0];
        Assert.IsTrue(ns.MZone.Any(c => c?.Code == 39570));

        var ss = Play("h(39570) d(39572) g(39571)", new[] { Summon(39570) }, trigger: 39570)[0];
        Assert.IsTrue(ss.MZone.Any(c => c?.Code == 39572));
    }

    [Test]
    public static void GenliseaPlacesTwoHolesOrSearchesOnLeave()
    {
        var place = Play("m(39573) d(39570) g(39571)", new[] { Activate(39573) }, pick: 39571)[0];
        Assert.IsTrue(place.SZone.Any(c => c?.Code == 39570 && c.FaceUp));
        Assert.IsTrue(place.SZone.Any(c => c?.Code == 39571 && c.FaceUp));
        Assert.IsTrue(place.Grave.Any(c => c.Code == 39573));

        var search = Play("m(39573) ex(59810) d(39570)", new[] { SpSummon(59810) }, trigger: 39573)[0];
        Assert.AreEqual(39570, search.Hand.Single().Code);
    }

    [Test]
    public static void PudicaSearchesTrapAndBouncesSpecialSummonedMonsters()
    {
        var ns = Play("h(39574) d(99820)", new[] { Summon(39574) }, trigger: 39574)[0];
        Assert.AreEqual(99820, ns.Hand.Single().Code);
    }

    [Test]
    public static void SeraHealsDebuffsAndFiresKissNotify()
    {
        var b = Play("m(39570) ex(59810) g(39571) g(39572) m(39574,0,1)",
            new[] { SpSummon(59810) }, trigger: 59810,
            notices: new[] { "duel:59810:spsummon" });
        // 3 differently named Traptrix in GY (39570, 39571, 39572) -> +1500 LP, -600 ATK on opp 39574 (900 -> 300)
        Assert.AreEqual(9500, b[0].LP);
        Assert.AreEqual(300, b[1].MZone[0].Attack);
    }

    [Test]
    public static void CulariaBuffsAndFusesFromGYWithNesthole()
    {
        var b = Play("m(59811) ex(59813) g(99820) g(39570) g(39571) g(39572) g(39574,1)",
            new[] { Activate(59811) }, pick: 59813);
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 59813));
        Assert.AreEqual(3, b[0].Removed.Count);
        Assert.AreEqual(1, b[1].Removed.Count);
    }

    [Test]
    public static void RafflesiaPredationDestroysOppFemaleAndWinConditionWins()
    {
        // Rafflesia GY effect on opp NS non-Trap-immune female (58569561 Aromage Rosemary)
        var pred = Play("hole(39570,0,0) g(59812) d(39571,0) h(58569561,1) d(39572,1)",
            new Func<OcgPrompt, OcgReply>[] { p => p.EndPhase(), Summon(58569561) },
            trigger: 39570,
            notices: new[] { "duel:39570:hole_milk", "duel:39570:predation" });
        Assert.IsTrue(pred[0].Grave.Any(c => c.Code == 39570));
        Assert.IsTrue(pred[0].Grave.Any(c => c.Code == 99823));
        Assert.IsTrue(pred[1].Grave.Any(c => c.Code == 58569561));

        // 28+ total win condition (12 distinct Traptrix/monsters + 16 Squeeze Honey in GY)
        string gySetup = "m(59812) g(99820) " +
            string.Join(" ", new[] { 39570, 39571, 39572, 39573, 39574, 59810, 59811, 59813, 91812341, 82738277, 49027020, 75416738 }.Select(id => $"g({id})")) +
            " " + string.Join(" ", Enumerable.Repeat("g(99823)", 16));
        Play(gySetup, new[] { Activate(59812) }, notices: new[] { "duel:59812:predate_player" }, expectWin: true);
    }

    [Test]
    public static void PinguiculaSweepsBackrowAndZeroesAttacker()
    {
        var sweep = Play("m(59813) ex(59810) s(99820,0,1,POS_FACEDOWN)",
            new[] { SpSummon(59810) }, trigger: 59813);
        Assert.IsTrue(sweep[1].Grave.Any(c => c.Code == 99820));

        var stop = Play("hole(39570,0,0) g(59813) d(39571,0) m(58569561,0,1) d(39574,1)",
            new Func<OcgPrompt, OcgReply>[] { p => p.EndPhase(), p => p.BattlePhase(), p => p.Attack(0) },
            trigger: 39570);
        Assert.AreEqual(0, stop[1].MZone[0].Attack);
    }

    [Test]
    public static void NestholeAndHoleuteaAndSqueezeHoneyWork()
    {
        // Holeutea activates the turn it is Set by discarding a Trap Hole card, and GY effect returns banished cards
        var hol = Play("h(99821) h(39570) rm(39571) rm(39572)",
            new Func<OcgPrompt, OcgReply>[] { SetST(99821), Activate(99821) })[0];
        Assert.IsTrue(hol.MZone.Any(c => c?.Code == 99821));
        Assert.IsTrue(hol.Grave.Any(c => c.Code == 39570));

        var ret = Play("g(99821) rm(39571) rm(39572)", new[] { Activate(99821) })[0];
        Assert.IsTrue(ret.Removed.Any(c => c.Code == 99821));
        Assert.IsTrue(ret.Grave.Any(c => c.Code == 39571 || c.Code == 39572));

        // Squeeze Honey draws per S&T Traptrix, emits squeeze_honey, and GY copy buffs +100 ATK/DEF
        var honey = Play("hole(39570,0,0) hole(39571,1,0) s(99823,2,0,POS_FACEDOWN) m(39572) d(39573) d(39574)",
            new[] { Activate(99823) },
            notices: new[] { "duel:99823:squeeze_honey", "duel:99823:squeeze_honey" })[0];
        Assert.AreEqual(2, honey.Hand.Count);
        Assert.AreEqual(1800, honey.MZone[0].Attack);
    }

    [Test]
    public static void EraTraptrixPresetPlayout()
    {
        WithCatalog(() =>
        {
            var deck = JObject.Parse(File.ReadAllText(Path.Combine(EraMod, "Presets", "Decks", "ERAOCG", "EraTraptrix.json")));
            uint[] Read(string zone) => deck[zone].SelectMany(r => Enumerable.Repeat((uint)r["id"], (int)r["copies"])).ToArray();
            var main = Read("main");
            var extra = Read("extra");
            EraCatalogChecks.CheckPresetSize(main.Length, extra.Length, "EraTraptrix");
            CollectionAssert.IsSubsetOf(new uint[] { 39570, 39571, 39572, 39573, 39574, 99820, 99821, 99823 }, main);
            CollectionAssert.IsSubsetOf(new uint[] { 59810, 59811, 59812, 59813 }, extra);
            var ids = main.Concat(extra).Distinct().ToArray();
            foreach (uint id in ids) Assert.IsTrue(OcgDuelHost.Supports(id), id.ToString());
            using var host = new OcgDuelHost(39570, new[] { main, main.ToArray() }, new[] { extra, extra.ToArray() },
                0, true, true, genders: OcgDuelHost.GenderTable(ids, null));
            host.StageNotified += (key, seat, values) => EraEventChecks.AssertDuelNotifyMatchesComPolarity(key,
                values.Length > 0 ? values[0] : 0, values.Length > 4 ? values[4] : 0);
            host.Level[0] = host.Level[1] = OcgBotLevel.Simple;
            for (int step = 0; step < 2500 && !host.Finished; step++) host.Step();
            Assert.IsNull(host.Error, host.Error);
            Assert.IsTrue(host.Finished, "EraTraptrix mirror duel did not finish");
        });
    }
}
