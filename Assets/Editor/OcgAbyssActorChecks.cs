using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public static class OcgAbyssActorChecks
{
    static readonly string Root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
    static readonly string Mod = Path.Combine(Root, "Mods", "OcgScriptsEra");
    static readonly string OcgMod = Path.Combine(Root, "Mods", "OcgScripts");

    static void WithCatalog(Action check)
    {
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraAbyssActor.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "eraocg_archetypes.json")));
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
EraGenderTable={[39873]=1,[39874]=1,[59830]=1,[59831]=1,[7279373]=1,[24907044]=1,[65477143]=1,[78310590]=1}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function m(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_MZONE,seq or 0,pos or POS_FACEUP_ATTACK,true) end
local function s(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,seq or 0,pos or POS_FACEUP,true) end
local function f(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,5,POS_FACEUP,true) end
local function pz(id,seq,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_PZONE,seq or 0,POS_FACEUP,true) end
local function g(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_GRAVE,0,POS_FACEUP,true) end
local function d(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_DECK,0,POS_FACEDOWN) end
local function h(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_HAND,0,POS_FACEUP) end
local function ex(id,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_EXTRA,0,pos or POS_FACEDOWN) end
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

    static OcgPlayerBoard[] Play(string setup, Func<OcgPrompt, OcgReply>[] commands,
        uint trigger = 0, uint pick = 0, bool? yesNo = null,
        string[] notices = null, string verify = null, Action<OcgPrompt> final = null)
    {
        const string name = "abyssactor_scenario.lua";
        var board = new OcgBoard();
        var received = new List<string>();
        WithCatalog(() =>
        {
            OcgLibrary.SetVirtualScript(name, Setup + setup + "\nDebug.ReloadFieldEnd()");
            try
            {
                using var duel = OcgDuel.Create(39873);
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
                                duel.Respond(trigger != 0 && p.Activatable.Exists(a => a.Card.Code == trigger)
                                    ? p.Chain(p.Activatable.FindIndex(a => a.Card.Code == trigger))
                                    : p.Activatable.Exists(a => a.Forced) ? p.Chain(p.Activatable.FindIndex(a => a.Forced)) : p.Pass());
                            else if ((p.Kind == OcgPromptKind.YesNo || p.Kind == OcgPromptKind.EffectYesNo) && yesNo.HasValue)
                                duel.Respond(yesNo.Value ? p.Yes() : p.No());
                            else if (p.Kind == OcgPromptKind.SelectCard && pick != 0 && p.Cards.Exists(c => c.Card.Code == pick))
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
    public static void LibidoDramatistSearchesScriptAndSummonsFromPZone()
    {
        var b = Play("h(39873) d(79806)", new[] { Summon(39873) }, trigger: 39873, yesNo: true)[0];
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 39873));
        Assert.IsTrue(b.Hand.Any(c => c.Code == 79806));

        // P-Zone Special Summon when own Spell activates
        var b2 = Play("pz(39873) h(79805)", new[] { Activate(79805) }, trigger: 39873)[0];
        Assert.IsTrue(b2.MZone.Any(c => c?.Code == 39873));
    }

    [Test]
    public static void WallowMadonnaSummonsSelfAndPlacesDramatist()
    {
        var b = Play("pz(39874) d(39873)", new[] { Activate(39874) }, yesNo: false)[0];
        Assert.AreEqual(7000, b.LP);
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 39874));
        Assert.IsTrue(b.SZone.Any(c => c?.Code == 39873));
    }

    [Test]
    public static void WallowMadonnaOnOpponentFieldScoutsFemaleOnScriptActivation()
    {
        var b = Play("pz(39874,0,1) d(7279373,1) m(39873) m(24907044,0,1) h(79806)",
            new[] { Activate(79806) }, notices: new[] { "duel:79806:audition" });
        // Opponent's Wallow Madonna triggered on 79806 activation -> scouted 7279373 from opp Deck to P0's field and destroyed itself
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 7279373));
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 24907044));
        Assert.IsFalse(b[1].SZone.Any(c => c?.Code == 39874));
    }

    [Test]
    public static void TingleLittleStarSearchesStudioAndSwapsWithSTMonster()
    {
        var b = Play("m(39873) ex(59830) d(79805) pz(39874)",
            new[] { SpSummon(59830), Activate(59830) }, trigger: 59830)[0];
        Assert.IsTrue(b.Hand.Any(c => c.Code == 79805));
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 39874));
        Assert.IsTrue(b.SZone.Any(c => c?.Code == 59830));
    }

    [Test]
    public static void SexyHeroineForcesAttackPositionAndGainsAtkOnDamage()
    {
        var b = Play("m(59831) m(24907044,0,1,POS_FACEUP_DEFENSE) h(79806)",
            Array.Empty<Func<OcgPrompt, OcgReply>>(),
            verify: @"local tc=Duel.GetFieldCard(1,LOCATION_MZONE,0)
assert(tc and tc:IsPosition(POS_FACEUP_ATTACK))");
        Assert.AreEqual(2500, b[0].MZone[0].Attack);
    }

    [Test]
    public static void PassioneStudioGeneratesFilmThatBurnsAndSelfDestructs()
    {
        var b = Play("f(79805) m(39873) m(24907044,0,1) h(79806)",
            new[] { Activate(79806) },
            notices: new[] { "duel:79806:audition" });
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 24907044));
        Assert.IsTrue(b[1].SZone.Any(c => c?.Code == 179805 && c.FaceUp));
    }

    [Test]
    public static void AbyssHaremNegatesAndFiresHaremTrigger()
    {
        var b = Play("m(39873) m(39874,1) s(79808,0,0,POS_FACEDOWN) m(24907044,0,1)",
            new Func<OcgPrompt, OcgReply>[] { p => p.EndPhase(), p => p.EndPhase(), Activate(79808) },
            notices: new[] { "duel:79808:harem" });
        Assert.IsTrue(b[0].Grave.Any(c => c.Code == 79808));
    }

    [Test]
    public static void ShootingPreparationPlacesFemaleAndFiresPrepTrigger()
    {
        var b = Play("h(79809) d(39874)", new[] { Activate(79809) },
            notices: new[] { "duel:79809:prep" });
        Assert.IsTrue(b[0].SZone.Any(c => c?.Code == 39874 && c.FaceUp));
    }

    [Test]
    public static void AbyssActorPresetPlayout()
    {
        WithCatalog(() =>
        {
            var deck = JObject.Parse(File.ReadAllText(Path.Combine(Mod, "Presets", "Decks", "ERAOCG", "EraAbyssActor.json")));
            uint[] Read(string zone) => deck[zone].SelectMany(r => Enumerable.Repeat((uint)r["id"], (int)r["copies"])).ToArray();
            var main = Read("main");
            var extra = Read("extra");
            EraCatalogChecks.CheckPresetSize(main.Length, extra.Length, "EraAbyssActor");
            CollectionAssert.IsSubsetOf(new uint[] { 39873, 39874, 79805, 79806, 79807, 79808, 79809 }, main);
            CollectionAssert.IsSubsetOf(new uint[] { 59830, 59831 }, extra);
            var ids = main.Concat(extra).Distinct().ToArray();
            foreach (uint id in ids) Assert.IsTrue(OcgDuelHost.Supports(id), id.ToString());
            using var host = new OcgDuelHost(39873, new[] { main, main.ToArray() }, new[] { extra, extra.ToArray() },
                0, true, true, genders: OcgDuelHost.GenderTable(ids, null));
            host.StageNotified += (key, seat, values) => EraEventChecks.AssertDuelNotifyMatchesComPolarity(key,
                values.Length > 0 ? values[0] : 0, values.Length > 4 ? values[4] : 0);
            host.Level[0] = host.Level[1] = OcgBotLevel.Simple;
            for (int step = 0; step < 2500 && !host.Finished; step++) host.Step();
            Assert.IsNull(host.Error, host.Error);
            Assert.IsTrue(host.Finished, "EraAbyssActor mirror duel did not finish");
        });
    }
}
