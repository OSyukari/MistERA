using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public static class OcgVaalmonicaChecks
{
    static readonly string Root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
    static readonly string Mod = Path.Combine(Root, "Mods", "OcgScriptsEra");

    static void WithCatalog(Action check)
    {
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        foreach (string module in new[] { "EraVaalmonica", "EraOrc", "EraSlime" })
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
EraGenderTable={[39643]=1,[59643]=1,[23093373]=1,[3048768]=1,[30432463]=1,[1340142]=1,[2815176]=1,[76821171]=1,[39920]=2,[39757]=1}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function m(id,seq,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_MZONE,seq or 0,POS_FACEUP_ATTACK,true) end
local function pz(id,seq,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_PZONE,seq or 0,POS_FACEUP,true) end
local function fz(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,5,POS_FACEUP,true) end
local function st(id,seq,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,seq or 1,POS_FACEDOWN,true) end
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

    static OcgPlayerBoard[] Play(string setup, Func<OcgPrompt, OcgReply>[] commands,
        uint trigger = 0, uint pick = 0, int optionIndex = 0, bool yesNo = true,
        string[] notices = null, string verify = null, Action<OcgPrompt> final = null)
    {
        const string name = "vaalmonica_scenario.lua";
        var board = new OcgBoard();
        var received = new List<string>();
        WithCatalog(() =>
        {
            OcgLibrary.SetVirtualScript(name, Setup + setup + "\nDebug.ReloadFieldEnd()");
            try
            {
                using var duel = OcgDuel.Create(39643);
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
                                EraEventChecks.AssertDuelNotifyMatchesComPolarity(key,
                                    values.Count > 0 ? values[0] : 0, values.Count > 4 ? values[4] : 0);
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
                                int idx = command > 0 && trigger != 0
                                    ? p.Activatable.FindIndex(a => a.Card.Code == trigger)
                                    : -1;
                                duel.Respond(idx >= 0 ? p.Chain(idx) : p.Pass());
                            }
                            else if (p.Kind == OcgPromptKind.Option)
                            {
                                int idx = Math.Min(optionIndex, p.Values.Count - 1);
                                duel.Respond(p.Choose(Math.Max(0, idx)));
                            }
                            else if (p.Kind == OcgPromptKind.YesNo || p.Kind == OcgPromptKind.EffectYesNo)
                            {
                                duel.Respond(yesNo ? p.Yes() : p.No());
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
                Assert.Fail("No final prompt for " + setup + " after " + command + " commands");
            }
            finally { OcgLibrary.RemoveVirtualScript(name); }
        });
        return board.Players;
    }

    [Test]
    public static void SuccubePendulumSummonsSelettriceGainsCountersAndSelfSummons()
    {
        const string field = @"
local sc=pz(39643,0)
d(23093373)
sc:AddCounter(0x6a,3)";
        var b1 = Play(field, new Func<OcgPrompt, OcgReply>[] { Activate(39643) },
            verify: @"local sel=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_MZONE,0,nil,23093373)
assert(sel and sel:IsHasEffect(EFFECT_ERA_AROUSED) and sel:IsHasEffect(EFFECT_ERA_TOUCH))");
        Assert.IsTrue(b1[0].MZone.Any(c => c?.Code == 23093373));

        var b2 = Play(field, new Func<OcgPrompt, OcgReply>[] { Activate(39643), p => p.EndPhase() },
            trigger: 39643);
        Assert.IsTrue(b2[0].MZone.Any(c => c?.Code == 23093373));
        Assert.IsTrue(b2[0].MZone.Any(c => c?.Code == 39643));
    }

    [Test]
    public static void SuccubeMonsterCopiesSucchiareFromDeck()
    {
        var b = Play("m(39643) m(23093373,1) pz(3048768,0) d(79628) m(39757,0,1)",
            new[] { Activate(39643) }, optionIndex: 0,
            notices: new[] { "duel:79628:suck_breast" });
        Assert.AreEqual(8500, b[0].LP);
        Assert.AreEqual(79628u, b[0].Grave.Single().Code);
        Assert.AreEqual(39757u, b[1].Removed.Single().Code);
    }

    [Test]
    public static void LasciviaBanishesMalesCopiesQuickAndMovesToPendulumZone()
    {
        var b = Play(@"
local lc=m(59643)
m(39920,0,1)
m(39757,1,1)
pz(3048768,0)
g(79628)
m(23093373,1)",
            new[] { Activate(59643) }, optionIndex: 1,
            notices: new[] { "duel:79628:oral" });
        Assert.AreEqual(7500, b[0].LP);
        Assert.IsTrue(b[0].Hand.Count == 0 || b[0].Hand.Any(c => c.Code != 0));
    }

    [Test]
    public static void LasciviaPendulumCountersBuffAndTributeSummon()
    {
        var b = Play(@"
local lc=pz(59643,0)
m(23093373,0)
h(79628)
m(39757,0,1)",
            new[] { Activate(79628), Activate(59643) }, optionIndex: 0,
            notices: new[] { "duel:59643:counter", "duel:79628:suck_breast" });
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 59643));
        Assert.IsTrue(b[0].Grave.Any(c => c.Code == 23093373));
    }

    [Test]
    public static void LettaramoreSummonsImmuneSelettriceAndSearches()
    {
        var b1 = Play("h(79625) d(23093373)", new[] { Activate(79625) },
            verify: @"local sel=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_MZONE,0,nil,23093373)
assert(sel and sel:IsHasEffect(EFFECT_IMMUNE_EFFECT))");
        Assert.IsTrue(b1[0].MZone.Any(c => c?.Code == 23093373));

        var b2 = Play("h(79625) m(23093373) d(79628)", new[] { Activate(79625) });
        Assert.AreEqual(79628u, b2[0].Hand.Single().Code);
    }

    [Test]
    public static void CerimoniaAppliesHealBoostAndDamageMill()
    {
        var b1 = Play("h(79626) pz(39643,0) m(23093373)", new[] { Activate(79626) }, optionIndex: 0);
        Assert.AreEqual(8500, b1[0].LP);
        Assert.Greater(b1[0].MZone[0].Attack, 1200);

        var b2 = Play("h(79626) pz(39643,0) m(23093373) d(39643) d(79628) d(99640)",
            new[] { Activate(79626) }, optionIndex: 1, yesNo: true,
            notices: new[] { "duel:79626:breast" });
        Assert.AreEqual(7500, b2[0].LP);
        Assert.AreEqual(4, b2[0].Grave.Count);
    }

    [Test]
    public static void EsserfrecciaAppliesDamageZeroStatsAndArousal()
    {
        var b = Play("h(79627) pz(39643,0) m(23093373) m(39757,0,1)",
            new[] { Activate(79627) }, optionIndex: 1, pick: 39757,
            notices: new[] { "duel:79627:devil_arrow_other" },
            verify: @"local tc=Duel.GetFieldCard(1,LOCATION_MZONE,0)
assert(tc and tc:GetAttack()==0 and tc:IsHasEffect(EFFECT_ERA_AROUSED) and tc:IsHasEffect(EFFECT_ERA_TOUCH))");
        Assert.AreEqual(7500, b[0].LP);
    }

    [Test]
    public static void LasciviousVoiceSearchesMillsAndStealsFemale()
    {
        var b1 = Play("h(79632) d(39643) d(79628)", new[] { Activate(79632) }, yesNo: true);
        Assert.AreEqual(39643u, b1[0].Hand.Single().Code);
        Assert.AreEqual(79628u, b1[0].Grave.Single().Code);
        Assert.AreEqual(79632u, b1[0].SZone[5].Code);

        var b2 = Play(@"
fz(79632)
m(23093373)
local sc=pz(39643,0)
sc:AddCounter(0x6a,3)
g(39757,1)",
            new[] { Activate(79632) }, yesNo: true,
            verify: @"local tc=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_MZONE,0,nil,39757)
assert(tc and tc:IsHasEffect(EFFECT_ERA_AROUSED) and tc:IsHasEffect(EFFECT_ERA_TOUCH))");
        Assert.IsTrue(b2[0].MZone.Any(c => c?.Code == 39757 && c.Owner == 1));
        Assert.IsTrue(b2[0].Grave.Any(c => c.Code == 79632));
    }

    [Test]
    public static void VaalmonicaTrapsApplyBothModesWithLascivia()
    {
        var b1 = Play("m(59643) st(99640,1) d(23093373)", new[] { Activate(99640) },
            optionIndex: 2, yesNo: true,
            notices: new[] { "duel:99640:anal", "duel:99640:vaginal" });
        Assert.AreEqual(8000, b1[0].LP);
        Assert.IsTrue(b1[0].MZone.Any(c => c?.Code == 23093373));

        var b2 = Play("m(59643) st(99641,1) m(39757,0,1)", new[] { Activate(99641) },
            optionIndex: 2,
            notices: new[] { "duel:99641:kiss", "duel:99641:expose" });
        Assert.AreEqual(8000, b2[0].LP);
        Assert.IsFalse(b2[1].MZone[0].FaceUp);

        var b3 = Play("m(59643) st(99642,1) fz(79632,1) m(39757,0,1)", new[] { Activate(99642) },
            optionIndex: 2, pick: 39757,
            notices: new[] { "duel:99642:paizuri_oral" });
        Assert.AreEqual(8000, b3[0].LP);
        Assert.IsTrue(b3[1].Grave.Any(c => c.Code == 79632));
        Assert.IsTrue(b3[1].Removed.Any(c => c.Code == 39757));
    }

    [Test]
    public static void VaalmonicaPresetPlayout()
    {
        WithCatalog(() =>
        {
            var deck = JObject.Parse(File.ReadAllText(Path.Combine(Mod, "Presets", "Decks", "ERAOCG", "EraVaalmonica.json")));
            uint[] Read(string zone) => deck[zone].SelectMany(r => Enumerable.Repeat((uint)r["id"], (int)r["copies"])).ToArray();
            var main = Read("main");
            var extra = Read("extra");
            EraCatalogChecks.CheckPresetSize(main.Length, extra.Length, "EraVaalmonica");
            CollectionAssert.IsSubsetOf(new uint[] { 39643, 79625, 79626, 79627, 79628, 79632, 99640, 99641, 99642 }, main);
            CollectionAssert.Contains(extra, 59643u);
            var ids = main.Concat(extra).Distinct().ToArray();
            foreach (uint id in ids) Assert.IsTrue(OcgDuelHost.Supports(id), id.ToString());
            using var host = new OcgDuelHost(39643, new[] { main, main.ToArray() }, new[] { extra, extra.ToArray() },
                0, true, true, genders: OcgDuelHost.GenderTable(ids, null));
            host.StageNotified += (key, seat, values) => EraEventChecks.AssertDuelNotifyMatchesComPolarity(key,
                values.Length > 0 ? values[0] : 0, values.Length > 4 ? values[4] : 0);
            host.Level[0] = host.Level[1] = OcgBotLevel.Simple;
            for (int step = 0; step < 2500 && !host.Finished; step++) host.Step();
            Assert.IsNull(host.Error, host.Error);
            Assert.IsTrue(host.Finished, "Vaalmonica mirror duel did not finish");
        });
    }
}
