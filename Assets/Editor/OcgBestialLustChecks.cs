using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public static class OcgBestialLustChecks
{
    static readonly string Root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
    static readonly string Mod = Path.Combine(Root, "Mods", "OcgScriptsEra");

    static void WithCatalog(Action check)
    {
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        foreach (string module in new[] { "EraBestialLust", "EraSlime" })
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
EraGenderTable={[39940]=2,[39941]=2,[39942]=2,[39943]=2,[39944]=2,[59940]=2,[39757]=1,[39758]=1}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function m(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_MZONE,seq or 0,pos or POS_FACEUP_ATTACK,true) end
local function s(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,seq or 0,pos or POS_FACEUP,true) end
local function g(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_GRAVE,0,POS_FACEUP,true) end
local function d(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_DECK,0,POS_FACEDOWN) end
local function h(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_HAND,0,POS_FACEUP) end
local function ex(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_EXTRA,0,POS_FACEDOWN) end
local function bm(id,seq)
  local tc=Debug.AddCard(id,1,0,LOCATION_SZONE,seq or 0,POS_FACEUP,true)
  local e1=Effect.CreateEffect(tc)
  e1:SetType(EFFECT_TYPE_SINGLE)
  e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
  e1:SetCode(EFFECT_CHANGE_TYPE)
  e1:SetValue(TYPE_SPELL+TYPE_CONTINUOUS)
  e1:SetReset(RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET)
  tc:RegisterEffect(e1)
  tc:RegisterFlagEffect(ERA_FLAG_BROODMARE or 0xe0f7,RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET,0,1)
  return tc
end
";

    static Func<OcgPrompt, OcgReply> Activate(uint code) => p =>
    {
        int i = p.Activatable.FindIndex(a => a.Card.Code == code);
        Assert.GreaterOrEqual(i, 0, "Activation " + code);
        return p.Activate(i);
    };

    static OcgReply Battle(OcgPrompt p) => p.BattlePhase();
    static OcgReply End(OcgPrompt p) => p.EndPhase();
    static OcgReply Attack(OcgPrompt p)
    {
        Assert.GreaterOrEqual(p.Attackers.Count, 1);
        return p.Attack(0);
    }

    static OcgPlayerBoard[] Play(string setup, Func<OcgPrompt, OcgReply>[] commands,
        uint trigger = 0, uint pick = 0, string[] notices = null, string verify = null,
        Action<OcgPrompt> final = null)
    {
        const string name = "bestiallust_scenario.lua";
        var board = new OcgBoard();
        var received = new List<string>();
        WithCatalog(() =>
        {
            OcgLibrary.SetVirtualScript(name, Setup + setup + "\nDebug.ReloadFieldEnd()");
            try
            {
                using var duel = OcgDuel.Create(39940);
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
                                int doerCode = values.Count > 0 ? values[0] : 0;
                                int recvCode = values.Count > 4 ? values[4] : 0;
                                EraEventChecks.AssertDuelNotifyMatchesComPolarity(key, doerCode, recvCode);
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
                            else if (p.Kind == OcgPromptKind.SelectChain && trigger != 0 &&
                                     p.Activatable.Exists(a => a.Card.Code == trigger))
                                duel.Respond(p.Chain(p.Activatable.FindIndex(a => a.Card.Code == trigger)));
                            else if (p.Kind == OcgPromptKind.SelectCard && pick != 0 &&
                                     p.Cards.Exists(c => c.Card.Code == pick))
                                duel.Respond(p.Select(new[] { p.Cards.FindIndex(c => c.Card.Code == pick) }));
                            else duel.Respond(OcgSimpleBot.Choose(p, 0, 0, null));
                        }
                        o += len;
                    }
                }
                Assert.Fail("No final main or battle prompt for " + setup + " after " + command + " commands");
            }
            finally { OcgLibrary.RemoveVirtualScript(name); }
        });
        return board.Players;
    }

    [Test]
    public static void BattlePhaseHandSummonPlacesDenAndSearches()
    {
        var b = Play("h(39940) d(79950)",
            new Func<OcgPrompt, OcgReply>[] { Battle },
            trigger: 39940)[0];
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 39940 && c.FaceUp));
        Assert.IsTrue(b.SZone.Any(c => c?.Code == 79950 && c.FaceUp));

        var b2 = Play("h(39941) d(39942)",
            new Func<OcgPrompt, OcgReply>[] { Battle },
            trigger: 39941)[0];
        Assert.IsTrue(b2.MZone.Any(c => c?.Code == 39941));
        Assert.IsTrue(b2.Hand.Any(c => c.Code == 39942));

        var b3 = Play("h(39942) d(79951)",
            new Func<OcgPrompt, OcgReply>[] { Battle },
            trigger: 39942)[0];
        Assert.IsTrue(b3.MZone.Any(c => c?.Code == 39942));
        Assert.IsTrue(b3.Hand.Any(c => c.Code == 79951));
    }

    [Test]
    public static void ScraZerosStatsAndGallyNegates()
    {
        var b = Play("h(39943) m(39940,0,1)",
            new Func<OcgPrompt, OcgReply>[] { Battle },
            trigger: 39943);
        Assert.AreEqual(0, b[1].MZone[0].Attack);
        Assert.AreEqual(0, b[1].MZone[0].Defense);

        Play("h(39944) m(39940,0,1)",
            new Func<OcgPrompt, OcgReply>[] { Battle },
            trigger: 39944,
            verify: @"local tc=Duel.GetFieldCard(1,LOCATION_MZONE,0)
assert(tc and tc:IsDisabled())");
    }

    [Test]
    public static void BattleDestroyFemaleCapturesBroodmareAndRecruits()
    {
        var b = Play("m(39940) m(39757,0,1) d(39941)",
            new Func<OcgPrompt, OcgReply>[] { Battle, Attack },
            trigger: 39940,
            notices: new[] { "duel:39940:capture" },
            verify: @"local tc=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_SZONE,0,nil,39757)
assert(tc and tc:GetFlagEffect(ERA_FLAG_BROODMARE or 0xe0f7)>0)");
        Assert.IsTrue(b[0].SZone.Any(c => c?.Code == 39757 && c.FaceUp && c.Owner == 1));
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 39941 && c.FaceUp));
    }

    [Test]
    public static void DirectAttackEmitsDirectAttackNotice()
    {
        var b = Play("m(39940)",
            new Func<OcgPrompt, OcgReply>[] { Battle, Attack },
            notices: new[] { "duel:39940:direct_attack" });
        Assert.AreEqual(5500, b[1].LP);
    }

    [Test]
    public static void KingMosaDoogContactFusionAndBirth()
    {
        var b = Play("m(39940) m(39941,1) bm(39757,0) ex(59940) d(39942)",
            new Func<OcgPrompt, OcgReply>[] { Battle, Activate(59940), Activate(59940) },
            notices: new[] { "duel:59940:birth" });
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 59940 && c.FaceUp));
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 39942 && c.FaceUp));
    }

    [Test]
    public static void MatingDenBuffsForcesAttackAndReacts()
    {
        var b = Play("m(39940) m(39941,1) s(79950,0) bm(39757,1) m(39942,0,1,POS_FACEUP_DEFENSE)",
            new Func<OcgPrompt, OcgReply>[] { Battle },
            notices: new[] { "duel:79950:reaction_pack", "duel:79950:reaction_pack_more" });
        Assert.AreEqual(3000, b[0].MZone[0].Attack);
        Assert.AreEqual(3000, b[0].MZone[1].Attack);
        Assert.IsTrue(b[1].MZone[0].Attacking);

        Play("m(59940) s(79950,0) bm(39757,1)",
            new Func<OcgPrompt, OcgReply>[] { Battle },
            notices: new[] { "duel:79950:reaction_king" });
    }

    [Test]
    public static void QuickPlaySpellsDriveVigilancePreyAndRecycle()
    {
        var b1 = Play("h(79951) g(39940)", new[] { Activate(79951) })[0];
        Assert.IsTrue(b1.MZone.Any(c => c?.Code == 39940 && c.FaceUp));

        var b2 = Play("h(79952) m(39940) s(79950,0,1)", new[] { Activate(79952) });
        Assert.IsTrue(b2[0].Hand.Any(c => c.Code == 39940));
        Assert.IsTrue(b2[1].Removed.Any(c => c.Code == 79950));

        var b3 = Play("h(79953) m(39940) m(39757,0,1)", new[] { Activate(79953) },
            notices: new[] { "duel:79953:capture" },
            verify: @"local tc=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_SZONE,0,nil,39757)
assert(tc and tc:GetFlagEffect(ERA_FLAG_BROODMARE or 0xe0f7)>0)");
        Assert.IsTrue(b3[0].Hand.Any(c => c.Code == 39940));
        Assert.IsTrue(b3[0].SZone.Any(c => c?.Code == 39757 && c.FaceUp));
    }

    [Test]
    public static void BestialLustPresetPlayout()
    {
        WithCatalog(() =>
        {
            var deck = JObject.Parse(File.ReadAllText(Path.Combine(Mod, "Presets", "Decks", "ERAOCG", "EraBestialLust.json")));
            uint[] Read(string zone) => deck[zone].SelectMany(r => Enumerable.Repeat((uint)r["id"], (int)r["copies"])).ToArray();
            var main = Read("main");
            var extra = Read("extra");
            EraCatalogChecks.CheckPresetSize(main.Length, extra.Length, "EraBestialLust");
            CollectionAssert.IsSubsetOf(new uint[] { 39940, 39941, 39942, 39943, 39944, 79950, 79951, 79952, 79953 }, main);
            CollectionAssert.Contains(extra, 59940u);
            var ids = main.Concat(extra).Distinct().ToArray();
            foreach (uint id in ids) Assert.IsTrue(OcgDuelHost.Supports(id), id.ToString());
            using var host = new OcgDuelHost(39940, new[] { main, main.ToArray() }, new[] { extra, extra.ToArray() },
                0, true, true, genders: OcgDuelHost.GenderTable(ids, null));
            host.StageNotified += (key, seat, values) => EraEventChecks.AssertDuelNotifyMatchesComPolarity(key,
                values.Length > 0 ? values[0] : 0, values.Length > 4 ? values[4] : 0);
            host.Level[0] = host.Level[1] = OcgBotLevel.Simple;
            for (int step = 0; step < 2500 && !host.Finished; step++) host.Step();
            Assert.IsNull(host.Error, host.Error);
            Assert.IsTrue(host.Finished, "BestialLust mirror duel did not finish");
        });
    }
}
