using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public static class OcgERANSOMChecks
{
    static readonly string Root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
    static readonly string Mod = Path.Combine(Root, "Mods", "OcgScriptsEra");

    static void WithCatalog(Action check)
    {
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        foreach (string module in new[] { "EraERANSOM", "EraMindControl" })
            OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", module + ".json")));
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
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function m(id,seq,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_MZONE,seq or 0,POS_FACEUP_ATTACK,true) end
local function s(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,seq or 0,pos or POS_FACEUP,true) end
local function g(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_GRAVE,0,POS_FACEUP,true) end
local function r(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_REMOVED,0,POS_FACEUP,true) end
local function d(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_DECK,0,POS_FACEDOWN) end
local function h(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_HAND,0,POS_FACEUP) end
";

    static Func<OcgPrompt, OcgReply> Activate(uint code) => p =>
    {
        int i = p.Activatable.FindIndex(a => a.Card.Code == code);
        Assert.GreaterOrEqual(i, 0, "Activation " + code);
        return p.Activate(i);
    };

    static OcgPlayerBoard[] Play(string setup, Func<OcgPrompt, OcgReply>[] commands,
        uint trigger = 0, uint pick = 0, int? option = null, bool? yesNo = null,
        string[] notices = null, string verify = null, Action<OcgPrompt> final = null)
    {
        const string name = "eransom_scenario.lua";
        var board = new OcgBoard();
        var received = new List<string>();
        WithCatalog(() =>
        {
            OcgLibrary.SetVirtualScript(name, Setup + setup + "\nDebug.ReloadFieldEnd()");
            try
            {
                using var duel = OcgDuel.Create(79715);
                Assert.IsTrue(duel.LoadScript(name), setup);
                duel.Start();
                var p = new OcgPrompt();
                var values = new List<int>();
                int command = 0;
                for (int step = 0; step < 400 && !duel.Ended; step++)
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
                                if (key != "duel:0:obtain_card")
                                {
                                    EraEventChecks.AssertDuelNotifyMatchesComPolarity(key,
                                        values.Count > 0 ? values[0] : 0,
                                        values.Count > 4 ? values[4] : 0);
                                    received.Add(key);
                                }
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
                                    CollectionAssert.AreEqual(notices ?? Array.Empty<string>(), received, setup);
                                    return;
                                }
                                duel.Respond(commands[command++](p));
                            }
                            else if (p.Kind == OcgPromptKind.SelectChain && trigger != 0 &&
                                     p.Activatable.Exists(a => a.Card.Code == trigger))
                                duel.Respond(p.Chain(p.Activatable.FindIndex(a => a.Card.Code == trigger)));
                            else if (p.Kind == OcgPromptKind.Option && option.HasValue && option.Value < p.Values.Count)
                                duel.Respond(p.Choose(option.Value));
                            else if ((p.Kind == OcgPromptKind.YesNo || p.Kind == OcgPromptKind.EffectYesNo) && yesNo.HasValue)
                                duel.Respond(yesNo.Value ? p.Yes() : p.No());
                            else if (p.Kind == OcgPromptKind.SelectCard && pick != 0 && p.Cards.Exists(c => c.Card.Code == pick))
                                duel.Respond(p.Select(new[] { p.Cards.FindIndex(c => c.Card.Code == pick) }));
                            else duel.Respond(OcgSimpleBot.Choose(p, 0, 0, null));
                        }
                        o += len;
                    }
                }
                Assert.Fail("No final prompt for " + setup + " after " + command + " commands");
            }
            finally { OcgLibrary.RemoveVirtualScript(name); }
        });
        return board.Players;
    }

    [Test]
    public static void MaliciousCodeHealsSearchesAndGeneratesWormWhenBanished()
    {
        var b = Play("m(179716) h(79715) d(79716) d(79715)",
            new[] { Activate(79715) }, yesNo: true);
        Assert.AreEqual(8500, b[0].LP);
        Assert.AreEqual(79716, b[0].Hand.Single().Code);
        Assert.AreEqual(179716, b[0].Removed.Single().Code);

        var b2 = Play("h(68337209) d(79715) d(32061192,1)",
            new[] { Activate(68337209) }, trigger: 79715, pick: 79715, yesNo: true);
        Assert.IsTrue(b2[0].Removed.Any(c => c.Code == 79715));
        Assert.AreEqual(179716, b2[1].Deck.First().Code, "Worm placed on bottom of opponent Deck");
    }

    [Test]
    public static void WormPassMillsPlantsTwoWormsAndRecoversFromGrave()
    {
        var b = Play("h(79716) d(32061192) d(79717) d(32061192,1)",
            new[] { Activate(79716) }, yesNo: true);
        Assert.AreEqual(79717, b[0].Hand.Single().Code);
        Assert.IsTrue(b[0].Grave.Any(c => c.Code == 32061192));
        Assert.AreEqual(2, b[1].Deck.Count(c => c.Code == 179716));

        var b2 = Play("g(79716) g(179716,1)", new[] { Activate(79716) });
        Assert.AreEqual(79716, b2[0].Hand.Single().Code);
        Assert.AreEqual(179716, b2[1].Removed.Single().Code);
    }

    [Test]
    public static void WormSendsSelfAndBothPlayersDrawAndRecover()
    {
        var b = Play("h(179716) d(32061192) d(69272449,1)", new[] { Activate(179716) });
        Assert.AreEqual(8500, b[0].LP);
        Assert.AreEqual(8500, b[1].LP);
        Assert.AreEqual(32061192, b[0].Hand.Single().Code);
        Assert.AreEqual(69272449, b[1].Hand.Single().Code);
        Assert.AreEqual(179716, b[0].Grave.Single().Code);
    }

    [Test]
    public static void TrojanCode1SearchesPassOrGeneratesPhotoAndBurnsOnRecovery()
    {
        var noWorm = Play("h(79717) g(32061192) d(79716)", new[] { Activate(79717) });
        Assert.AreEqual(79716, noWorm[0].Hand.Single().Code);

        var withWorm = Play("h(79717) g(32061192) d(179716,1)", new[] { Activate(79717) });
        Assert.AreEqual(179717, withWorm[0].Hand.Single().Code);

        var rec = Play("g(79717) g(179716,1) g(79840,1) g(79841,1)", new[] { Activate(79717) });
        Assert.AreEqual(79717, rec[0].Hand.Single().Code);
        Assert.AreEqual(7100, rec[1].LP);
        Assert.AreEqual(3, rec[1].Removed.Count);
    }

    [Test]
    public static void PhotoOptionsAndBanishPublishVanishWithExposeNotice()
    {
        var opt0 = Play("h(179717) d(32061192)", new[] { Activate(179717) }, option: 0);
        Assert.AreEqual(9000, opt0[0].LP);
        Assert.AreEqual(32061192, opt0[0].Hand.Single().Code);

        var opt1 = Play("h(179717)", new[] { Activate(179717) }, option: 1);
        Assert.AreEqual(2, opt1[1].Hand.Count);
        Assert.IsTrue(opt1[1].Hand.All(c => c.Code >= 79840 && c.Code <= 79848));

        var opt2 = Play("h(179717)", new[] { Activate(179717) }, option: 2,
            notices: new[] { "duel:179717:publish" });
        Assert.IsEmpty(opt2[0].Grave);
        Assert.IsEmpty(opt2[0].Removed);
        Assert.IsEmpty(opt2[0].Hand);

        var banish = Play("h(75500286) d(179717) d(32061192)",
            new[] { Activate(75500286) }, trigger: 179717, pick: 179717, yesNo: true,
            notices: new[] { "duel:179717:banish_publish" });
        Assert.IsFalse(banish[0].Removed.Any(c => c.Code == 179717));
        Assert.IsFalse(banish[0].Grave.Any(c => c.Code == 179717));
    }

    [Test]
    public static void TrojanCode2LocksOpponentCardAndHealsOnRecovery()
    {
        var noWorm = Play("h(79718) h(32061192) d(79716)", new[] { Activate(79718) });
        Assert.AreEqual(79716, noWorm[0].Hand.Single().Code);

        var locked = Play("h(79718) h(32061192) d(179716,1) h(32061192,1)",
            new[] { Activate(79718) }, pick: 32061192,
            verify: @"local lk=Duel.GetFirstMatchingCard(Card.IsCode,1,LOCATION_SZONE,0,nil,179718)
assert(lk and lk:GetFlagEffectLabel(179718)==32061192)");
        Assert.IsTrue(locked[1].SZone.Any(c => c?.Code == 179718 && c.FaceUp));

        var rec = Play("g(79718) r(179716,1) r(79840,1) r(79841,1)", new[] { Activate(79718) });
        Assert.AreEqual(79718, rec[0].Hand.Single().Code);
        Assert.AreEqual(8900, rec[0].LP);
        Assert.IsEmpty(rec[1].Removed);
    }

    [Test]
    public static void CardLockGeneratesMCOrVanishesWithoutStealAndStealsOnLeave()
    {
        var genMc = Play("s(179718,0,0)", new[] { Activate(179718) });
        Assert.AreEqual(2, genMc[0].Hand.Count);
        Assert.IsTrue(genMc[0].Hand.All(c => c.Code >= 79840 && c.Code <= 79848));
        Assert.IsTrue(genMc[0].SZone.Any(c => c?.Code == 179718));

        var unlock = Play("s(179718,0,0) g(79840) g(79841) g(79842) g(79843) h(32061192)",
            new[] { Activate(179718) });
        Assert.IsFalse(unlock[0].SZone.Any(c => c != null));
        Assert.IsEmpty(unlock[0].Grave);
        Assert.AreEqual(4, unlock[0].Removed.Count);
        Assert.IsEmpty(unlock[1].Hand, "Vanishing must not trigger the steal effect");
    }

    [Test]
    public static void MaliciousWareActivatesWithCyberseOffersOptionsAndReleasesAtEndPhase()
    {
        Play("s(99715,0,0,POS_FACEDOWN)", Array.Empty<Func<OcgPrompt, OcgReply>>(),
            final: p => Assert.IsFalse(p.Activatable.Exists(a => a.Card.Code == 99715)));

        var mcOpt = Play("s(99715,0,1,POS_FACEUP) d(179716,0)",
            new Func<OcgPrompt, OcgReply>[] { p => p.EndPhase() },
            trigger: 99715, option: 0);
        Assert.AreEqual(1, mcOpt[0].Hand.Count);
        Assert.IsTrue(mcOpt[0].Hand[0].Code >= 79840 && mcOpt[0].Hand[0].Code <= 79848);
        Assert.AreEqual(2, mcOpt[0].Deck.Count);

        var wagerOpt = Play("s(99715,0,1,POS_FACEUP) d(179716,0)",
            new Func<OcgPrompt, OcgReply>[] { p => p.EndPhase() },
            trigger: 99715, option: 1);
        Assert.AreEqual(179716, wagerOpt[0].Hand.Single().Code);

        var release = Play("s(99715,0,1,POS_FACEUP) d(179716,0) g(179716,0) g(79840,0) g(79841,0) g(79842,0)",
            new Func<OcgPrompt, OcgReply>[] { p => p.EndPhase() }, yesNo: true);
        Assert.AreEqual(99715, release[1].Grave.Single().Code);
        Assert.AreEqual(179716, release[0].Hand.Single().Code);
    }

    [Test]
    public static void ERANSOMPresetPlayout()
    {
        WithCatalog(() =>
        {
            var deck = JObject.Parse(File.ReadAllText(Path.Combine(Mod, "Presets", "Decks", "ERAOCG", "EraERANSOM.json")));
            uint[] Read(string zone) => deck[zone].SelectMany(r => Enumerable.Repeat((uint)r["id"], (int)r["copies"])).ToArray();
            var main = Read("main");
            var extra = Read("extra");
            EraCatalogChecks.CheckPresetSize(main.Length, extra.Length, "EraERANSOM");
            CollectionAssert.IsSubsetOf(new uint[] { 79715, 79716, 79717, 79718, 99715 }, main);
            var ids = main.Concat(extra).Distinct().ToArray();
            foreach (uint id in ids) Assert.IsTrue(OcgDuelHost.Supports(id), id.ToString());
            using var host = new OcgDuelHost(79715, new[] { main, main.ToArray() }, new[] { extra, extra.ToArray() },
                0, true, true, genders: OcgDuelHost.GenderTable(ids, null));
            host.StageNotified += (key, seat, values) =>
            {
                if (key != "duel:0:obtain_card")
                    EraEventChecks.AssertDuelNotifyMatchesComPolarity(key,
                        values.Length > 0 ? values[0] : 0, values.Length > 4 ? values[4] : 0);
            };
            host.Level[0] = host.Level[1] = OcgBotLevel.Simple;
            for (int step = 0; step < 2500 && !host.Finished; step++) host.Step();
            Assert.IsNull(host.Error, host.Error);
            Assert.IsTrue(host.Finished, "ERANSOM mirror duel did not finish");
        });
    }
}
