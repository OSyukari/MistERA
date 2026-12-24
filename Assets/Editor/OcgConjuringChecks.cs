using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public static class OcgConjuringChecks
{
    static readonly string Root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
    static readonly string Mod = Path.Combine(Root, "Mods", "OcgScriptsEra");

    static void WithCatalog(Action check)
    {
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        foreach (string module in new[] { "EraConjuring", "EraGeneric", "EraSlime", "EraSlaveTokens" })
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
EraGenderTable={[1669]=1,[39590]=2,[59591]=1,[59592]=1,[59593]=1,[39757]=1,[39758]=1}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function m(id,seq,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_MZONE,seq or 0,POS_FACEUP_ATTACK,true) end
local function s(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,seq or 0,pos or POS_FACEUP,true) end
local function fz(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,5,POS_FACEUP,true) end
local function g(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_GRAVE,0,POS_FACEUP,true) end
local function rm(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_REMOVED,0,POS_FACEUP,true) end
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

    static OcgReply Battle(OcgPrompt p) => p.BattlePhase();
    static OcgReply Attack(OcgPrompt p)
    {
        Assert.Greater(p.Attackers.Count, 0, "Expected an attacker");
        return p.Attack(0);
    }

    static OcgPlayerBoard[] Play(string setup, Func<OcgPrompt, OcgReply>[] commands,
        uint trigger = 0, uint pick = 0, string[] notices = null, string verify = null,
        Action<OcgPrompt> final = null, bool yesNo = true, int optionIndex = 0)
    {
        const string name = "conjuring_scenario.lua";
        var board = new OcgBoard();
        var received = new List<string>();
        WithCatalog(() =>
        {
            OcgLibrary.SetVirtualScript(name, Setup + setup + "\nDebug.ReloadFieldEnd()");
            try
            {
                using var duel = OcgDuel.Create(79585);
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
                                Assert.AreEqual(0, seat, key);
                                Assert.GreaterOrEqual(values.Count, 5, key);
                                EraEventChecks.AssertDuelNotifyMatchesComPolarity(key, values[0], values[4]);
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
                                    CollectionAssert.AreEqual(notices ?? Array.Empty<string>(), received, setup);
                                    return;
                                }
                                duel.Respond(commands[command++](p));
                            }
                            else if (p.Kind == OcgPromptKind.SelectChain)
                            {
                                int f = p.Activatable.FindIndex(a => a.Forced);
                                if (f >= 0)
                                    duel.Respond(p.Chain(f));
                                else if (command > 0 && trigger != 0 && p.Activatable.Exists(a => a.Card.Code == trigger))
                                    duel.Respond(p.Chain(p.Activatable.FindIndex(a => a.Card.Code == trigger)));
                                else
                                    duel.Respond(p.Pass());
                            }
                            else if (p.Kind == OcgPromptKind.EffectYesNo)
                                duel.Respond(command > 0 && trigger != 0 && p.Card.Code == trigger ? p.Yes() : p.No());
                            else if (p.Kind == OcgPromptKind.YesNo)
                                duel.Respond(yesNo ? p.Yes() : p.No());
                            else if (p.Kind == OcgPromptKind.Option)
                                duel.Respond(p.Choose(Math.Min(optionIndex, p.Values.Count - 1)));
                            else if (p.Kind == OcgPromptKind.SelectCard && pick != 0 && p.Cards.Exists(c => c.Card.Code == pick))
                                duel.Respond(p.Select(new[] { p.Cards.FindIndex(c => c.Card.Code == pick) }));
                            else
                                duel.Respond(OcgSimpleBot.Choose(p, 0, 0, null));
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
    public static void AssistantSpecialSummonsSetsConjuringSpellAndOverlaysIntoIdol()
    {
        var b = Play("h(1669) h(79581) d(79585) ex(59591) d(99580)",
            new[] { Activate(1669), SpSummon(59591) }, trigger: 1669, pick: 79585)[0];
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 59591));
        Assert.IsTrue(b.SZone.Any(c => c?.Code == 79585 && !c.FaceUp));
        Assert.IsTrue(b.Grave.Any(c => c.Code == 79581));
    }

    [Test]
    public static void ClownSendsFromDeckToBottomAndDrawsAndRecyclesWhenBanished()
    {
        var b = Play("h(39590) d(79581) d(79582)", new[] { Activate(39590) }, pick: 79581)[0];
        Assert.AreEqual(1, b.Hand.Count, "Returned self from hand to bottom of Deck and drew 1");
        Assert.IsTrue(b.Grave.Any(c => c.Code == 79581));
        Assert.IsTrue(b.Deck.Any(c => c.Code == 39590));

        // Banished trigger recycles up to 3 Conjuring cards and draws 1
        var b2 = Play("h(79581) m(1669) m(39757,0,1) m(39758,1,1) g(39590) g(79582) d(79585)",
            new[] { Activate(79581) }, trigger: 39590, pick: 39590, yesNo: true)[0];
        Assert.AreEqual(1, b2.Hand.Count, "Clown banish trigger drew 1 card");
    }

    [Test]
    public static void IdolHeroineAndStarXyzLadderViaRumShow()
    {
        // Idol (Rank 6) -> Heroine (Rank 7) -> RUM Show -> Star (Rank 9) with GY bonus materials
        var b = Play("m(1669) ex(59591) ex(59592) ex(59593) h(79586) g(39590) d(79581) d(99580) m(39757,0,1)",
            new[] { SpSummon(59591), SpSummon(59592), Activate(79586), Activate(59593) },
            pick: 59593,
            verify: @"local sc=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_MZONE,0,nil,59593)
assert(sc and sc:GetFlagEffect(59593)>0, 'Star PMG should be Awakened')");
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 59593));
        Assert.IsTrue(b[1].Deck.Any(c => c.Code == 39757), "Star PMG detached 2 materials to shuffle opponent monster into Deck");
    }

    [Test]
    public static void ShowtimePlacesEternalCalamityAndBanishesOnConjuringSpell()
    {
        var b = Play("m(1669) h(79585) d(99584) h(79582) s(79580,0,1) m(39757,0,1)",
            new[] { Activate(79585), Activate(79582) }, trigger: 79585, yesNo: true);
        Assert.AreEqual(79585u, b[0].SZone[5].Code);
        Assert.IsTrue(b[0].SZone.Any(c => c?.Code == 99584 && c.FaceUp));
        Assert.IsTrue(b[1].Removed.Any(c => c.Code == 79580), "Anti-Magic Arrows banished opponent S/T");
        Assert.IsTrue(b[1].Removed.Any(c => c.Code == 39757), "Showtime ③ banished opponent monster");
    }

    [Test]
    public static void CurtainRiseAddsOrTributesToSpecialSummonAssistant()
    {
        var b = Play("h(79580) d(1669) h(39590)", new[] { Activate(79580) }, yesNo: true)[0];
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 1669));
        Assert.IsTrue(b.Grave.Any(c => c.Code == 39590));
    }

    [Test]
    public static void EctoplasmerDestroysDarkSpellcasterAndBurnsBothPlayers()
    {
        var b = Play("m(1669) h(79583)", new[] { Activate(79583) });
        Assert.AreEqual(6000, b[0].LP);
        Assert.AreEqual(6000, b[1].LP);
        Assert.IsTrue(b[0].Grave.Any(c => c.Code == 1669));
    }

    [Test]
    public static void NightmareCrossNegatesLocksAndFiresCrossEventUnderShowtime()
    {
        var b = Play("m(1669) fz(79585) h(99580) m(39757,0,1)",
            new[] { Activate(99580) }, yesNo: true,
            notices: new[] { "duel:99580:cross" },
            verify: @"local tc=Duel.GetFieldCard(1,LOCATION_MZONE,0)
assert(tc and tc:IsHasEffect(EFFECT_CANNOT_ATTACK) and tc:IsHasEffect(EFFECT_CANNOT_BE_XYZ_MATERIAL))");
        Assert.IsTrue(b[0].Grave.Any(c => c.Code == 99580));
    }

    [Test]
    public static void DevilsScalesTributesBanishesAndFiresScalesEventUnderShowtime()
    {
        var b = Play("m(1669) fz(79585) h(99581) g(79581) m(39757,0,1)",
            new[] { Activate(99581) }, optionIndex: 0,
            notices: new[] { "duel:99581:scales" });
        Assert.IsTrue(b[1].Grave.Any(c => c.Code == 39757));
        Assert.IsTrue(b[0].Removed.Any(c => c.Code == 79581));
    }

    [Test]
    public static void EternalCalamityBuffsPmgAndReturnsAtEndPhase()
    {
        var b = Play("m(1669) g(99584) g(79580) g(79581) d(79582) d(79582,1)",
            new Func<OcgPrompt, OcgReply>[] { p => p.EndPhase() });
        Assert.IsTrue(b[0].SZone.Any(c => c?.Code == 99584 && c.FaceUp), "Eternal Calamity returned from GY at End Phase");
        Assert.AreEqual(2600, b[0].MZone[0].Attack, "2000 + 2 distinct Conjuring names * 300 = 2600");
    }

    [Test]
    public static void ConjuringPresetPlayout()
    {
        WithCatalog(() =>
        {
            var deck = JObject.Parse(File.ReadAllText(Path.Combine(Mod, "Presets", "Decks", "ERAOCG", "EraConjuring.json")));
            uint[] Read(string zone) => deck[zone].SelectMany(r => Enumerable.Repeat((uint)r["id"], (int)r["copies"])).ToArray();
            var main = Read("main");
            var extra = Read("extra");
            EraCatalogChecks.CheckPresetSize(main.Length, extra.Length, "EraConjuring");
            CollectionAssert.IsSubsetOf(new uint[] { 1669, 39590, 79580, 79581, 79582, 79583, 79585, 79586, 99580, 99581, 99584 }, main);
            CollectionAssert.IsSubsetOf(new uint[] { 59591, 59592, 59593 }, extra);
            var ids = main.Concat(extra).Distinct().ToArray();
            foreach (uint id in ids) Assert.IsTrue(OcgDuelHost.Supports(id), id.ToString());
            using var host = new OcgDuelHost(79585, new[] { main, main.ToArray() }, new[] { extra, extra.ToArray() },
                0, true, true, genders: OcgDuelHost.GenderTable(ids, null));
            host.StageNotified += (key, seat, values) => EraEventChecks.AssertDuelNotifyMatchesComPolarity(key,
                values.Length > 0 ? values[0] : 0, values.Length > 4 ? values[4] : 0);
            host.Level[0] = host.Level[1] = OcgBotLevel.Simple;
            for (int step = 0; step < 2500 && !host.Finished; step++) host.Step();
            Assert.IsNull(host.Error, host.Error);
            Assert.IsTrue(host.Finished, "Conjuring mirror duel did not finish");
        });
    }
}
