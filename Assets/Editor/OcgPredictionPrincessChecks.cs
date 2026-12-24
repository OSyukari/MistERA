using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public static class OcgPredictionPrincessChecks
{
    static readonly string Root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
    static readonly string Mod = Path.Combine(Root, "Mods", "OcgScriptsEra");
    static readonly string OcgMod = Path.Combine(Root, "Mods", "OcgScripts");

    static void WithCatalog(Action check)
    {
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "eraocg_archetypes.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraPredictionPrincess.json")));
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
EraGenderTable={[59520]=1,[59521]=1,[59522]=1,[59523]=1,[59524]=1,[59525]=1,[59526]=1,
[42932862]=1,[94997874]=1,[66069967]=1,[32231618]=1,[31118030]=1,[67503139]=1,[68625727]=1,[5010422]=1}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function m(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_MZONE,seq or 0,pos or POS_FACEUP_ATTACK,true) end
local function pz(id,seq,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_PZONE,seq or 0,POS_FACEUP,true) end
local function s(id,seq,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,seq or 0,POS_FACEDOWN,true) end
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

    static OcgReply End(OcgPrompt p) => p.EndPhase();

    static OcgPlayerBoard[] Play(string setup, Func<OcgPrompt, OcgReply>[] commands,
        uint trigger = 0, uint pick = 0, string[] notices = null, string verify = null,
        Action<OcgPrompt> final = null, bool yes = true, int optionIndex = 0)
    {
        const string name = "prediction_princess_scenario.lua";
        var board = new OcgBoard();
        var received = new List<string>();
        WithCatalog(() =>
        {
            OcgLibrary.SetVirtualScript(name, Setup + setup + "\nDebug.ReloadFieldEnd()");
            try
            {
                using var duel = OcgDuel.Create(59520);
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
                                else if (command > 0 && trigger != 0 && p.Activatable.Exists(a => a.Card.Code == trigger))
                                    duel.Respond(p.Chain(p.Activatable.FindIndex(a => a.Card.Code == trigger)));
                                else duel.Respond(p.Pass());
                            }
                            else if (p.Kind == OcgPromptKind.YesNo || p.Kind == OcgPromptKind.EffectYesNo)
                                duel.Respond(yes ? p.Yes() : p.No());
                            else if (p.Kind == OcgPromptKind.Option)
                                duel.Respond(p.Choose(Math.Min(optionIndex, p.Values.Count - 1)));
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
    public static void BibliomuseSearchesRitualAndMonsterAndLocksOppNonPp()
    {
        var b = Play("h(59526) h(59521) d(79526) d(59523)",
            new[] { Activate(59526) }, pick: 59521);
        Assert.IsTrue(b[0].Hand.Any(c => c.Code == 79526));
        Assert.IsTrue(b[0].Hand.Any(c => c.Code == 59523));
        Assert.IsTrue(b[0].Grave.Any(c => c.Code == 59521));

        // Continuous material lock & Skill Drain when opponent controls Lv9 Prediction Princess
        Play("m(59526,0,1) m(42932862,0,0) m(59521,1,1)", Array.Empty<Func<OcgPrompt, OcgReply>>(),
            verify: @"local bib=Duel.GetFieldCard(1,LOCATION_MZONE,0)
assert(bib and not bib:IsHasEffect(EFFECT_CANNOT_BE_LINK_MATERIAL))");

        Play("m(59526,0,1) m(42932862,0,0)", Array.Empty<Func<OcgPrompt, OcgReply>>(),
            verify: @"local bib=Duel.GetFieldCard(1,LOCATION_MZONE,0)
assert(bib and bib:IsHasEffect(EFFECT_CANNOT_BE_LINK_MATERIAL) and bib:IsHasEffect(EFFECT_CANNOT_BE_XYZ_MATERIAL))");
    }

    [Test]
    public static void AstromorriganSendsFaceDownToOpponentAndSearchesLv9()
    {
        var b = Play("pz(59523,0) d(59526) d(59524)",
            new[] { Activate(59523) }, pick: 59526,
            verify: @"local opp=Duel.GetFieldCard(1,LOCATION_MZONE,0)
assert(opp and opp:IsFacedown() and opp:IsCode(59526))");
        Assert.IsTrue(b[0].Hand.Any(c => c.Code == 59524));
        Assert.IsTrue(b[0].Extra.Any(c => c.Code == 59523));
    }

    [Test]
    public static void PetalelfPendulumBouncesAndMonsterMillsThenTributesToSearch()
    {
        var b1 = Play("pz(59522,0) m(59526,0,1)", new[] { Activate(59522) });
        Assert.IsTrue(b1[1].Hand.Any(c => c.Code == 59526));
        Assert.IsTrue(b1[0].Extra.Any(c => c.Code == 59522));

        var b2 = Play("h(59522) d(42932862) d(59523)",
            new[] { Summon(59522) }, trigger: 59522, pick: 42932862);
        Assert.IsTrue(b2[0].Grave.Any(c => c.Code == 42932862));
        Assert.IsTrue(b2[0].Hand.Any(c => c.Code == 59523));
        Assert.IsTrue(b2[0].Extra.Any(c => c.Code == 59522));
    }

    [Test]
    public static void SlavePredictionRitualUsesPendulumZoneMaterialAndGyFlips()
    {
        // Tribute Lv3 Coinorma in PZone as entire Tribute for DARK Lv9 Tarotreith, then GY effect flips Tarotreith face-down & recovers 79526
        var b = Play("h(79526) h(42932862) pz(59521,0)",
            new[] { Activate(79526), Activate(79526) }, optionIndex: 1,
            verify: @"local t=Duel.GetFieldCard(0,LOCATION_MZONE,0)
assert(t and t:IsCode(42932862) and t:IsPosition(POS_FACEDOWN_DEFENSE))");
        Assert.IsTrue(b[0].Hand.Any(c => c.Code == 79526));
        Assert.IsTrue(b[0].Extra.Any(c => c.Code == 59521));
    }

    [Test]
    public static void TarotslaveOverlaysFaceDownRitualFlipsFieldChainsAndPeeksHand()
    {
        var b = Play("m(42932862,0,0,POS_FACEDOWN_DEFENSE) m(59526,0,1,POS_FACEDOWN_DEFENSE) ex(59520) h(59523) d(79526) h(59521,1) d(59521,1)",
            new Func<OcgPrompt, OcgReply>[] { SpSummon(59520), Summon(59523), End },
            trigger: 59520,
            notices: new[] { "duel:59520:ss", "duel:59520:chain", "duel:59520:turnStart" },
            verify: @"local bib=Duel.GetFieldCard(1,LOCATION_MZONE,0)
assert(bib and bib:IsPosition(POS_FACEUP_DEFENSE))");
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 59520));
    }

    [Test]
    public static void CoinormaPendulumExposesOpponentWhenBibliomusePresent()
    {
        Play("pz(59521,0) m(59526,0,0)",
            new[] { Activate(59521) }, yes: true,
            notices: new[] { "duel:59521:p_expose" });
    }

    [Test]
    public static void ArrowsylphAndCrystaldinePendulumEffectsAndPeekNotices()
    {
        Play("pz(59524,0) h(59525) m(59526,0,1) d(59521,1) d(59522,1)",
            new[] { Activate(59524) }, yes: true,
            notices: new[] { "duel:59524:peek" },
            verify: @"local c=Duel.GetFieldCard(0,LOCATION_MZONE,0)
assert(c and c:IsCode(59525) and c:IsHasEffect(EFFECT_DIRECT_ATTACK))");

        Play("pz(59525,0) h(59524) m(59526,0,1) ex(59520,1)",
            new[] { Activate(59525) }, yes: true,
            notices: new[] { "duel:59525:peek" },
            verify: @"local c=Duel.GetFieldCard(0,LOCATION_MZONE,0)
assert(c and c:IsCode(59524) and c:IsHasEffect(EFFECT_DEFENSE_ATTACK))");
    }

    [Test]
    public static void PredictionPrincessPresetPlayout()
    {
        WithCatalog(() =>
        {
            var deck = JObject.Parse(File.ReadAllText(Path.Combine(Mod, "Presets", "Decks", "ERAOCG", "EraPredictionPrincess.json")));
            uint[] Read(string zone) => deck[zone].SelectMany(r => Enumerable.Repeat((uint)r["id"], (int)r["copies"])).ToArray();
            var main = Read("main");
            var extra = Read("extra");
            EraCatalogChecks.CheckPresetSize(main.Length, extra.Length, "EraPredictionPrincess");
            CollectionAssert.IsSubsetOf(new uint[] { 59521, 59522, 59523, 59524, 59525, 59526, 79526 }, main);
            CollectionAssert.IsSubsetOf(new uint[] { 59520 }, extra);
            var ids = main.Concat(extra).Distinct().ToArray();
            foreach (uint id in ids) Assert.IsTrue(OcgDuelHost.Supports(id), id.ToString());
            using var host = new OcgDuelHost(59520, new[] { main, main.ToArray() }, new[] { extra, extra.ToArray() },
                0, true, true, genders: OcgDuelHost.GenderTable(ids, null));
            host.StageNotified += (key, seat, values) =>
            {
                if (key.StartsWith("duel:5952", StringComparison.Ordinal))
                    EraEventChecks.AssertDuelNotifyMatchesComPolarity(key,
                        values.Length > 0 ? values[0] : 0, values.Length > 4 ? values[4] : 0);
            };
            host.Level[0] = host.Level[1] = OcgBotLevel.Simple;
            for (int step = 0; step < 2500 && !host.Finished; step++) host.Step();
            Assert.IsNull(host.Error, host.Error);
            Assert.IsTrue(host.Finished, "EraPredictionPrincess mirror duel did not finish");
        });
    }
}
