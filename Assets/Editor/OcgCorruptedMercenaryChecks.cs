using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public static class OcgCorruptedMercenaryChecks
{
    static readonly string Root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
    static readonly string Mod = Path.Combine(Root, "Mods", "OcgScriptsEra");

    static void WithCatalog(Action check)
    {
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        foreach (string module in new[] { "EraCorruptedMercenary", "EraGeneric" })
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
EraGenderTable={[39620]=2,[39621]=2,[39622]=2,[39623]=2,[39624]=2}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function m(id,seq,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_MZONE,seq or 0,POS_FACEUP_ATTACK,true) end
local function s(id,seq,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,seq or 0,POS_FACEUP,true) end
local function f(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,5,POS_FACEUP,true) end
local function d(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_DECK,0,POS_FACEDOWN) end
local function h(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_HAND,0,POS_FACEUP) end
";

    static Func<OcgPrompt, OcgReply> Activate(uint code) => p =>
    {
        int i = p.Activatable.FindIndex(a => a.Card.Code == code);
        Assert.GreaterOrEqual(i, 0, "Activation " + code);
        return p.Activate(i);
    };

    static OcgReply End(OcgPrompt p) => p.EndPhase();
    static OcgReply Battle(OcgPrompt p) => p.BattlePhase();

    static OcgPlayerBoard[] Play(string setup, Func<OcgPrompt, OcgReply>[] commands,
        string[] notices = null, Action<OcgPrompt> final = null, int seed = 39620)
    {
        const string name = "cm_scenario.lua";
        var board = new OcgBoard();
        var received = new List<string>();
        WithCatalog(() =>
        {
            OcgLibrary.SetVirtualScript(name, Setup + setup + "\nDebug.ReloadFieldEnd()");
            try
            {
                using var duel = OcgDuel.Create((uint)seed);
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
                                    board.Read(duel, true);
                                    if (notices != null)
                                        CollectionAssert.AreEqual(notices, received, setup);
                                    return;
                                }
                                duel.Respond(commands[command++](p));
                            }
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
    public static void HandIgnitionSummonsToOpponentOncePerName()
    {
        var b = Play("h(39620) h(39620)", new[] { Activate(39620) },
            final: p => Assert.IsFalse(p.Activatable.Exists(a => a.Card.Code == 39620)));
        Assert.AreEqual(1, b[0].Hand.Count(c => c.Code == 39620));
        Assert.IsTrue(b[1].MZone.Any(c => c?.Code == 39620 && c.Attack == 2500));
    }

    [Test]
    public static void DrugStacksCountersAndBurnsAtThreeOrMore()
    {
        // With Outpost (79871), each End Phase runs twice: Turn 1 adds 2 counters (no burn, +1000 ATK);
        // Turn 3 adds 3rd counter (600 burn) and 4th counter (800 burn) -> 1400 total damage, +2000 ATK.
        var b = Play("m(39620) f(79871) d(39621) d(39621) d(39621) d(39621,1) d(39621,1) d(39621,1)",
            new Func<OcgPrompt, OcgReply>[] { End, End, End, End },
            notices: new[] { "duel:39620:endPhase", "duel:39620:endPhase" });
        Assert.AreEqual(6600, b[0].LP);
        Assert.AreEqual(8000, b[1].LP);
        Assert.AreEqual(4500, b[0].MZone[0].Attack);
    }

    [Test]
    public static void PetyAndIzuriBurnSelfWithoutContractAndOpponentWithContract()
    {
        var self = Play("m(39621) m(39624,1) d(39620) d(39620,1)",
            new Func<OcgPrompt, OcgReply>[] { End },
            notices: new[] { "duel:39621:endPhase", "duel:39624:endPhase" });
        Assert.AreEqual(8000 - 800 - 400, self[0].LP);
        Assert.AreEqual(8000, self[1].LP);
        Assert.AreEqual(3000, self[0].MZone[0].Attack);
        Assert.AreEqual(3000, self[0].MZone[1].Attack);

        var redirected = Play("m(39621) m(39624,1) s(79870) m(39620,0,1) d(39620) d(39620,1)",
            new Func<OcgPrompt, OcgReply>[] { End },
            notices: new[] { "duel:39621:endPhase", "duel:39624:endPhase" });
        Assert.AreEqual(8000, redirected[0].LP);
        Assert.AreEqual(8000 - 800 - 200, redirected[1].LP);
    }

    [Test]
    public static void ContractSearchesProtectsFromBattleAndIsOncePerTurn()
    {
        var b = Play("h(79870) h(79870) d(39620) m(39621) m(39622,0,1)",
            new Func<OcgPrompt, OcgReply>[] { Activate(79870) },
            final: p => Assert.IsFalse(p.Activatable.Exists(a => a.Card.Code == 79870)));
        Assert.IsTrue(b[0].Hand.Any(c => c.Code == 39620));
        Assert.IsTrue(b[0].SZone.Any(c => c?.Code == 79870));
    }

    [Test]
    public static void OutpostDoublesEndPhaseAndGrantsExtraSummon()
    {
        var b = Play("f(79871) m(39621) h(39620) h(39624) d(39622) d(39622,1)",
            new Func<OcgPrompt, OcgReply>[] { End },
            notices: new[] { "duel:39621:endPhase", "duel:39621:endPhase" });
        Assert.AreEqual(6400, b[0].LP);
        Assert.AreEqual(3500, b[0].MZone[0].Attack);
    }

    [Test]
    public static void WairoAndTaidaBuffAndTossCoinsInEndPhase()
    {
        var b = Play("m(39622) m(39623,1) d(39620) d(39620) d(39620,1) d(39620,1)",
            new Func<OcgPrompt, OcgReply>[] { End });
        Assert.AreEqual(3000, b[0].MZone[0].Attack);
        Assert.AreEqual(3000, b[0].MZone[1].Attack);
    }

    [Test]
    public static void CorruptedMercenaryPresetPlayout()
    {
        WithCatalog(() =>
        {
            var deck = JObject.Parse(File.ReadAllText(Path.Combine(Mod, "Presets", "Decks", "ERAOCG", "EraCorruptedMercenary.json")));
            uint[] Read(string zone) => deck[zone].SelectMany(r => Enumerable.Repeat((uint)r["id"], (int)r["copies"])).ToArray();
            var main = Read("main");
            var extra = Read("extra");
            EraCatalogChecks.CheckPresetSize(main.Length, extra.Length, "EraCorruptedMercenary");
            CollectionAssert.IsSubsetOf(new uint[] { 39620, 39621, 39622, 39623, 39624, 79870, 79871 }, main);
            var ids = main.Concat(extra).Distinct().ToArray();
            foreach (uint id in ids) Assert.IsTrue(OcgDuelHost.Supports(id), id.ToString());
            using var host = new OcgDuelHost(39620, new[] { main, main.ToArray() }, new[] { extra, extra.ToArray() },
                0, true, true, genders: OcgDuelHost.GenderTable(ids, null));
            host.StageNotified += (key, seat, values) => EraEventChecks.AssertDuelNotifyMatchesComPolarity(key,
                values.Length > 0 ? values[0] : 0, values.Length > 4 ? values[4] : 0);
            host.Level[0] = host.Level[1] = OcgBotLevel.Simple;
            for (int step = 0; step < 2500 && !host.Finished; step++) host.Step();
            Assert.IsNull(host.Error, host.Error);
            Assert.IsTrue(host.Finished, "CorruptedMercenary mirror duel did not finish");
        });
    }
}
