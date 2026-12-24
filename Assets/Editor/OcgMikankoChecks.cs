using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public static class OcgMikankoChecks
{
    static readonly string Root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
    static readonly string Mod = Path.Combine(Root, "Mods", "OcgScriptsEra");

    static void WithCatalog(Action check)
    {
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        foreach (string module in new[] { "EraMikanko", "EraGeneric", "EraSlime" })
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
EraGenderTable={[18377261]=1,[54862960]=1,[6327734]=1,[81260679]=1,[75771170]=1,[39757]=1}
EraCardTable={[79500]=true,[79501]=true,[79503]=true,[79504]=true,[99500]=true}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function m(id,seq,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_MZONE,seq or 0,POS_FACEUP_ATTACK,true) end
local function s(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,seq or 0,pos or POS_FACEUP,true) end
local function f(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,5,POS_FACEUP,true) end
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

    static OcgReply Battle(OcgPrompt p) => p.BattlePhase();
    static OcgReply Attack(OcgPrompt p)
    {
        Assert.GreaterOrEqual(p.Attackers.Count, 1);
        return p.Attack(0);
    }

    static OcgPlayerBoard[] Play(string setup, Func<OcgPrompt, OcgReply>[] commands,
        uint[] triggers = null, uint pick = 0, string[] notices = null, string verify = null,
        Action<OcgPrompt> final = null)
    {
        const string name = "mikanko_scenario.lua";
        var board = new OcgBoard();
        var received = new List<string>();
        var triggerSet = triggers != null ? new HashSet<uint>(triggers) : null;
        WithCatalog(() =>
        {
            OcgLibrary.SetVirtualScript(name, Setup + setup + "\nDebug.ReloadFieldEnd()");
            try
            {
                using var duel = OcgDuel.Create(79500);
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
                            if (key.StartsWith("duel:", StringComparison.Ordinal) && !key.StartsWith("duel:0:", StringComparison.Ordinal))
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
                            else if (p.Kind == OcgPromptKind.SelectChain && triggerSet != null &&
                                     p.Activatable.Exists(a => triggerSet.Contains(a.Card.Code)))
                            {
                                duel.Respond(p.Chain(p.Activatable.FindIndex(a => triggerSet.Contains(a.Card.Code))));
                            }
                            else if (p.Kind == OcgPromptKind.YesNo || p.Kind == OcgPromptKind.EffectYesNo)
                                duel.Respond(p.Yes());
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
                Assert.Fail("No final main or battle prompt for " + setup + " after " + command + " commands");
            }
            finally { OcgLibrary.RemoveVirtualScript(name); }
        });
        return board.Players;
    }

    [Test]
    public static void ShrineActivateBanishesRitualsSummonsMikankoAndSearchesWhenHandBanished()
    {
        var b = Play("h(79500) h(81260679) d(75771170) d(18377261) d(43527730)",
            new[] { Activate(79500) },
            notices: new[] { "duel:79500:activate" },
            verify: @"local tc=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_MZONE,0,nil,18377261)
assert(tc and tc:IsHasEffect(EFFECT_ERA_TOUCH))")[0];
        CollectionAssert.AreEquivalent(new uint[] { 81260679, 75771170 }, b.Removed.Select(c => c.Code));
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 18377261));
        Assert.AreEqual(43527730u, b.Hand.Single().Code);
    }

    [Test]
    public static void ShrinePaysHalfLpToBoostMikankoAndCapturesDefeatedFemale()
    {
        var b = Play("f(79500) m(18377261) m(39757,0,1)",
            new Func<OcgPrompt, OcgReply>[] { Activate(79500), Battle, Attack },
            triggers: new uint[] { 79500 },
            notices: new[] { "duel:79500:ritual", "duel:79500:capture" },
            verify: @"local tc=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_MZONE,0,nil,39757)
assert(tc and tc:IsSetCard(SET_MIKANKO) and tc:IsPosition(POS_FACEUP_DEFENSE))");
        Assert.AreEqual(5000, b[0].LP, "8000 -> 4000 paid -> +1000 recovered from 39757 original ATK");
        Assert.AreEqual(4000, b[0].MZone[0].Attack);
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 39757));
        Assert.IsEmpty(b[1].Grave);
    }

    [Test]
    public static void PeachOfferingProtectsEraAndBouncesEquip()
    {
        var b = Play("f(79500) s(79501,0) m(18377261) h(43527730) h(5318639) d(18377261)",
            new[] { Activate(43527730), Activate(5318639), Activate(79501) },
            pick: 79500)[0];
        Assert.AreEqual(79500u, b.SZone[5]?.Code, "Peach Offering protects E.R.A Field Spell once per turn");
        Assert.IsTrue(b.Hand.Any(c => c.Code == 43527730), "Equip Spell returned to hand");
    }

    [Test]
    public static void HarvestDanceArousesDebuffsRecoversStealsAndRecyclesRitualSpell()
    {
        var b = Play("m(18377261,0) m(54862960,1) m(39757,0,1) h(79503) d(79504)",
            new[] { Activate(79503), Activate(79503) },
            notices: new[] { "duel:79503:harvest" },
            verify: @"local tc=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_MZONE,0,nil,39757)
assert(tc and tc:IsSetCard(SET_MIKANKO) and Era.IsAroused(tc))");
        Assert.AreEqual(10400, b[0].LP, "8000 + 800 * 3 Female monsters");
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 39757));
        Assert.AreEqual(79504u, b[0].Hand.Single().Code);
        Assert.AreEqual(79503u, b[0].Removed.Single().Code);
    }

    [Test]
    public static void EclipseRitualSummonsBanishedOhimeAndRecyclesShrine()
    {
        var b = Play("r(81260679) h(79504) h(18377261) h(54862960) d(79500)",
            new[] { Activate(79504), Activate(79504) },
            notices: new[] { "duel:79504:ritual" },
            verify: @"local tc=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_MZONE,0,nil,81260679)
assert(tc and tc:GetFlagEffect(79504)>0 and tc:IsSetCard(SET_MIKANKO))")[0];
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 81260679));
        Assert.AreEqual(79500u, b.Hand.Single().Code);
        Assert.AreEqual(79504u, b.Removed.Single().Code);
    }

    [Test]
    public static void AmeNoUzumeProtectsAndSummonsBanishedOhimeOnOpponentsTurn()
    {
        var b = Play("s(99500,0,0,POS_FACEDOWN) m(18377261) r(81260679) d(18377261) d(39757,1)",
            new Func<OcgPrompt, OcgReply>[] { p => p.EndPhase(), p => p.EndPhase() },
            triggers: new uint[] { 99500 },
            notices: new[] { "duel:99500:dance", "duel:99500:ohime" })[0];
        Assert.IsTrue(b.Removed.Any(c => c.Code == 99500));
        Assert.IsTrue(b.Hand.Any(c => c.Code == 81260679), "Ohime returned to hand during End Phase");
    }

    [Test]
    public static void MikankoPresetPlayout()
    {
        WithCatalog(() =>
        {
            var deck = JObject.Parse(File.ReadAllText(Path.Combine(Mod, "Presets", "Decks", "ERAOCG", "EraMikanko.json")));
            uint[] Read(string zone) => deck[zone].SelectMany(r => Enumerable.Repeat((uint)r["id"], (int)r["copies"])).ToArray();
            var main = Read("main");
            var extra = Read("extra");
            EraCatalogChecks.CheckPresetSize(main.Length, extra.Length, "EraMikanko");
            CollectionAssert.IsSubsetOf(new uint[] { 79500, 79501, 79503, 79504, 99500 }, main);
            var ids = main.Concat(extra).Distinct().ToArray();
            foreach (uint id in ids) Assert.IsTrue(OcgDuelHost.Supports(id), id.ToString());
            using var host = new OcgDuelHost(79500, new[] { main, main.ToArray() }, new[] { extra, extra.ToArray() },
                0, true, true, genders: OcgDuelHost.GenderTable(ids, null));
            host.StageNotified += (key, seat, values) =>
            {
                if (key.StartsWith("duel:", StringComparison.Ordinal) && !key.StartsWith("duel:0:", StringComparison.Ordinal))
                    EraEventChecks.AssertDuelNotifyMatchesComPolarity(key,
                        values.Length > 0 ? values[0] : 0, values.Length > 4 ? values[4] : 0);
            };
            host.Level[0] = host.Level[1] = OcgBotLevel.Simple;
            for (int step = 0; step < 2500 && !host.Finished; step++) host.Step();
            Assert.IsNull(host.Error, host.Error);
            Assert.IsTrue(host.Finished, "Mikanko mirror duel did not finish");
        });
    }
}
