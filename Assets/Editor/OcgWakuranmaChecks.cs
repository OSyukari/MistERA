using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public class OcgWakuranmaChecks
{
    static readonly string Root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
    static readonly string Mod = Path.Combine(Root, "Mods", "OcgScriptsEra");
    static readonly string OcgMod = Path.Combine(Root, "Mods", "OcgScripts");

    static void WithCatalog(Action check)
    {
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "eraocg_archetypes.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraSlaveTokens.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraWakuranma.json")));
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
EraGenderTable={[40070]=1,[40071]=1,[40072]=1,[40073]=1,[40074]=1,[40075]=1,[40076]=1,[40077]=1,[40078]=3,[40079]=1,[40080]=1,[40081]=1,[40083]=1,[40084]=1,[99073]=1,
[38033121]=1,[46986414]=2}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function m(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_MZONE,seq or 0,pos or POS_FACEUP_ATTACK,true) end
local function f(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,5,POS_FACEUP,true) end
local function s(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,seq or 0,pos or POS_FACEDOWN,true) end
local function g(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_GRAVE,0,POS_FACEUP,true) end
local function rm(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_REMOVED,0,POS_FACEUP,true) end
local function d(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_DECK,0,POS_FACEDOWN) end
local function h(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_HAND,0,POS_FACEUP) end
local function ex(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_EXTRA,0,POS_FACEDOWN) end
";

    static Func<OcgPrompt, OcgReply> Activate(uint code) => p =>
    {
        int i = p.Activatable.FindIndex(a => a.Card.Code == code);
        Assert.GreaterOrEqual(i, 0, "Activation " + code + " (avail: " + string.Join(",", p.Activatable.Select(a => a.Card.Code)) + ")");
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

    static OcgReply Battle(OcgPrompt p) => p.BattlePhase();
    static OcgReply End(OcgPrompt p) => p.EndPhase();

    static OcgPlayerBoard[] Play(string setup, Func<OcgPrompt, OcgReply>[] commands,
        uint trigger = 0, uint pick = 0, string[] notices = null, string verify = null,
        bool yes = true, int optionIndex = 0, bool allowDuelEnd = false)
    {
        const string name = "wakuranma_scenario.lua";
        var board = new OcgBoard();
        var received = new List<string>();
        WithCatalog(() =>
        {
            OcgLibrary.SetVirtualScript(name, Setup + setup + "\nDebug.ReloadFieldEnd()");
            try
            {
                using var duel = OcgDuel.Create(40070);
                Assert.IsTrue(duel.LoadScript(name), setup);
                duel.Start();
                var p = new OcgPrompt();
                var values = new List<int>();
                int command = 0;
                bool triggered = false;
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
                                else if (command > 0 && trigger != 0 && !triggered && p.Activatable.Exists(a => a.Card.Code == trigger))
                                {
                                    triggered = true;
                                    duel.Respond(p.Chain(p.Activatable.FindIndex(a => a.Card.Code == trigger)));
                                }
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
                if (allowDuelEnd && duel.Ended)
                {
                    board.Read(duel, true);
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
    public void LowerMonstersSearchReviveStampMarksAndConquerArmor()
    {
        // 40070 searches Honey Hole on Normal Summon
        var b1 = Play("h(40070) d(99070)",
            new[] { Summon(40070) }, trigger: 40070);
        Assert.IsTrue(b1[0].Hand.Any(c => c.Code == 99070));

        // 40070 ② destroys opponent S/T and changes self to Defense
        var b1b = Play("m(40070,0) s(99071,0,1)",
            new[] { Activate(40070) });
        Assert.IsTrue(b1b[1].Grave.Any(c => c.Code == 99071));

        // 40071 revives 40070 at 0/0 (via EffectYesNo), then ② stamps both marks onto opponent monster
        Play("h(40071) g(40070) m(38033121,0,1)",
            new[] { Summon(40071), Activate(40071) },
            verify: @"local opp=Duel.GetFieldCard(1,LOCATION_MZONE,0)
assert(Era.Wakuranma.HasBit(opp,0) and Era.Wakuranma.HasBit(opp,1), 'Expected bits 0 & 1 stamped')
assert(Era.Wakuranma.Count(opp)==2)");

        // 40070 attacked by stronger Male monster (Dark Magician 2500 > 2000 DEF) -> equipped as Meat Armor +800 ATK
        Play("m(46986414,0,0) m(40070,0,1)",
            new Func<OcgPrompt, OcgReply>[] { Battle, Attack(46986414) }, trigger: 40070,
            notices: new[] { "duel:40070:conquered" },
            verify: @"local dm=Duel.GetFieldCard(0,LOCATION_MZONE,0)
assert(dm and dm:GetAttack()==3300, 'Expected 2500+800=3300, got '..(dm and dm:GetAttack() or -1))
assert(Era.Wakuranma.HasBit(dm,0))");
    }

    [Test]
    public void PudicaAndArachnocampaAndSeraAndCulariaWork()
    {
        // 40074 Quick SS from hand & stamps bit 4 (nectar_spray)
        Play("h(40074) m(38033121,0,1)",
            new[] { Activate(40074) },
            notices: new[] { "duel:40074:nectar_spray" },
            verify: @"local opp=Duel.GetFieldCard(1,LOCATION_MZONE,0)
assert(Era.Wakuranma.HasBit(opp,4))");

        // 40075 Link-1 Summon -> SS opponent monster from Deck with Sera mark
        Play("m(40070,0) ex(40075) d(38033121,1)",
            new[] { SpSummon(40075) }, trigger: 40075,
            notices: new[] { "duel:40075:lure" },
            verify: @"local opp=Duel.GetMatchingGroup(Card.IsCode,1,LOCATION_MZONE,0,nil,38033121):GetFirst()
assert(opp and Era.Wakuranma.HasBit(opp,9), '40075 expected 38033121 with bit 9, got '..tostring(opp and Era.Wakuranma.GetMask(opp)))");

        // 40080 Link-2 Summon -> revive opponent GY monster with 4 random marks & negated
        Play("m(40070,0) m(40071,1) ex(40080) g(38033121,1)",
            new[] { SpSummon(40080) }, trigger: 40080, yes: true,
            notices: new[] { "duel:40080:drag_back" },
            verify: @"local opp=Duel.GetMatchingGroup(Card.IsCode,1,LOCATION_MZONE,0,nil,38033121):GetFirst()
assert(opp and Era.Wakuranma.Count(opp)==4 and opp:IsDisabled(), '40080 expected 4 marks & disabled, got count='..tostring(opp and Era.Wakuranma.Count(opp))..' dis='..tostring(opp and opp:IsDisabled()))");
    }

    [Test]
    public void AtypusMarksDebuffsAndLethalDirectAttackWins()
    {
        // 40078 ③ stamps bit 12 + 0/0, ② grants direct attack when all opp monsters marked; lethal direct attack wins!
        Play("m(40078,0) m(38033121,0,1)\nDebug.SetPlayerInfo(1,1000,0,0)",
            new Func<OcgPrompt, OcgReply>[] { Activate(40078), Battle, Attack(40078) },
            notices: new[] { "duel:40078:web_lingerie_f", "duel:40078:direct_capture" },
            allowDuelEnd: true);
    }

    [Test]
    public void XyzMonstersRafflesiaPinguiculaAllomerusAndHuntingGroundWork()
    {
        // 40077 End Phase stamps bit 11 and attaches Xyz Material; 77510 searches on activation & stamps in End Phase
        Play("h(77510) d(40070) m(40077,0) m(38033121,0,1) d(40071,1)",
            new Func<OcgPrompt, OcgReply>[] { Activate(77510), End }, trigger: 40077,
            notices: new[] { "duel:40077:harvest_f", "duel:77510:hunt_mark" },
            verify: @"local pin=Duel.GetFieldCard(0,LOCATION_MZONE,0)
assert(pin and pin:GetOverlayCount()==1, 'Expected 1 overlay, got '..(pin and pin:GetOverlayCount() or -1))");

        // 40079 ② takes permanent control & adds Wakuranma setcode when target has 4+ marks
        Play("m(40079,0) m(38033121,0,1)\nEra.Wakuranma.AddRandom(Duel.GetFieldCard(1,LOCATION_MZONE,0),4)",
            new[] { Activate(40079) },
            notices: new[] { "duel:40079:control" },
            verify: @"local dmg=Duel.GetFieldCard(0,LOCATION_MZONE,0)
assert(dmg and dmg:IsCode(38033121) and dmg:IsSetCard(0xe7b))");
    }

    [Test]
    public void HoneyHoleTrapsCaptureReleaseAndTrapMonsterWork()
    {
        // 99070 activates from hand when controlling no monsters
        var b1 = Play("h(99070) d(40070)", new[] { Activate(99070) },
            verify: @"local tc=Duel.GetFieldCard(0,LOCATION_MZONE,0)
assert(tc and tc:IsCode(40070) and tc:GetAttack()==0 and tc:GetDefense()==0)");
        Assert.IsTrue(b1[0].Grave.Any(c => c.Code == 99070));

        // 99072 captures face-up opponent monster, stays face-up, then releases it with GY marks
        Play("s(99072,0,0,POS_FACEDOWN) g(40070) g(40071) m(38033121,0,1) d(40070) d(40071,1)",
            new Func<OcgPrompt, OcgReply>[] { Activate(99072), End }, trigger: 99072, optionIndex: 1,
            notices: new[] { "duel:99072:capture", "duel:99072:release_f" },
            verify: @"local opp=Duel.GetFieldCard(1,LOCATION_MZONE,0)
assert(opp and opp:IsCode(38033121) and Era.Wakuranma.HasBit(opp,0) and Era.Wakuranma.HasBit(opp,1))");

        // 99073 summons itself as Normal Monster (200/2600)
        Play("s(99073,0,0,POS_FACEDOWN)", new[] { Activate(99073) }, yes: false,
            verify: @"local h=Duel.GetFieldCard(0,LOCATION_MZONE,0)
assert(h and h:IsCode(99073) and h:GetAttack()==200 and h:GetDefense()==2600 and not h:IsType(TYPE_TRAP))");
    }

    [Test]
    public void WakuranmaPresetPlayout()
    {
        WithCatalog(() =>
        {
            var deck = JObject.Parse(File.ReadAllText(Path.Combine(Mod, "Presets", "Decks", "ERAOCG", "EraWakuranma.json")));
            uint[] Read(string zone) => deck[zone].SelectMany(r => Enumerable.Repeat((uint)r["id"], (int)r["copies"])).ToArray();
            var main = Read("main");
            var extra = Read("extra");
            EraCatalogChecks.CheckPresetSize(main.Length, extra.Length, "EraWakuranma");
            CollectionAssert.IsSubsetOf(new uint[] { 40070, 40071, 40072, 40073, 40074, 40081, 40083, 40084, 77510, 99070, 99073 }, main);
            CollectionAssert.IsSubsetOf(new uint[] { 40075, 40076, 40077, 40078, 40079, 40080 }, extra);
            var ids = main.Concat(extra).Distinct().ToArray();
            foreach (uint id in ids) Assert.IsTrue(OcgDuelHost.Supports(id), id.ToString());
            using var host = new OcgDuelHost(40070, new[] { main, main.ToArray() }, new[] { extra, extra.ToArray() },
                0, true, true, genders: OcgDuelHost.GenderTable(ids, null));
            host.StageNotified += (key, seat, values) =>
            {
                if (key.StartsWith("duel:4007", StringComparison.Ordinal)
                    || key.StartsWith("duel:4008", StringComparison.Ordinal)
                    || key.StartsWith("duel:7751", StringComparison.Ordinal)
                    || key.StartsWith("duel:9907", StringComparison.Ordinal))
                    EraEventChecks.AssertDuelNotifyMatchesComPolarity(key,
                        values.Length > 0 ? values[0] : 0, values.Length > 4 ? values[4] : 0);
            };
            host.Level[0] = host.Level[1] = OcgBotLevel.Simple;
            for (int step = 0; step < 2500 && !host.Finished; step++) host.Step();
            Assert.IsNull(host.Error, host.Error);
            Assert.IsTrue(host.Finished, "EraWakuranma mirror duel did not finish");
        });
    }
}
