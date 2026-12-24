using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public static class OcgSuccubusGirlChecks
{
    static readonly string Root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
    static readonly string Mod = Path.Combine(Root, "Mods", "OcgScriptsEra");
    static readonly string OcgMod = Path.Combine(Root, "Mods", "OcgScripts");

    static void WithCatalog(Action check)
    {
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "eraocg_archetypes.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraSuccubusGirl.json")));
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
EraGenderTable={[59850]=1,[59851]=1,[59852]=1,[59853]=1,[59854]=1,[99625]=1,
[38033121]=1,[56132807]=1,[7198399]=1,[34318086]=1,[20747792]=1,[2501624]=1}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function m(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_MZONE,seq or 0,pos or POS_FACEUP_ATTACK,true) end
local function f(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,5,POS_FACEUP,true) end
local function s(id,seq,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,seq or 0,POS_FACEDOWN,true) end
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

    static OcgReply End(OcgPrompt p) => p.EndPhase();

    static OcgPlayerBoard[] Play(string setup, Func<OcgPrompt, OcgReply>[] commands,
        uint trigger = 0, uint pick = 0, string[] notices = null, string verify = null,
        Action<OcgPrompt> final = null, bool yes = true, int optionIndex = 0)
    {
        const string name = "succubus_girl_scenario.lua";
        var board = new OcgBoard();
        var received = new List<string>();
        WithCatalog(() =>
        {
            OcgLibrary.SetVirtualScript(name, Setup + setup + "\nDebug.ReloadFieldEnd()");
            try
            {
                using var duel = OcgDuel.Create(59850);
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
    public static void BedroomSearchesAndFusesDarkSuccubusGirlAndGeneratesNectar()
    {
        var b = Play("h(79900) d(38033121) d(79902) ex(59850) d(38033121,1) d(56132807,1)",
            new Func<OcgPrompt, OcgReply>[] { Activate(79900), Activate(79900), End },
            pick: 38033121,
            notices: new[] { "duel:79900:bedroom", "duel:59850:price" },
            verify: @"local bsg=Duel.GetFieldCard(0,LOCATION_MZONE,0)
assert(bsg and bsg:IsCode(59850) and bsg:IsRace(RACE_FIEND) and bsg:IsRace(RACE_SPELLCASTER))
assert(bsg:GetAttack()==2600, 'Expected 2000 + 2*300 = 2600, got '..bsg:GetAttack())");
        Assert.AreEqual(7500, b[0].LP);
        Assert.AreEqual(2, b[0].Grave.Count(c => c.Code == 159850));
        Assert.IsNotNull(b[0].SZone[5]);
        Assert.AreEqual(79900u, b[0].SZone[5].Code);
    }

    [Test]
    public static void PinkCurtainFusesAppleSuccubusGirlAndNectarBuffsAtk()
    {
        var b = Play("h(79901) d(56132807) ex(59851) h(159850)",
            new[] { Activate(79901), Activate(59851), Activate(159850) },
            notices: new[] { "duel:79901:pink_curtain" },
            verify: @"local a=Duel.GetFieldCard(0,LOCATION_MZONE,0)
assert(a and a:IsCode(59851))
assert(a:GetAttack()==2300, 'Expected 1200 + 2*200 (2 Nectars in GY) + 700 = 2300, got '..a:GetAttack())");
        Assert.AreEqual(7000, b[0].LP);
        Assert.IsTrue(b[0].Hand.Any(c => c.Code == 79901));
    }

    [Test]
    public static void ChocolateSearchesAndLemonRecruitsNegatedMaterial()
    {
        var b1 = Play("m(59852,0) g(159850) d(79902)", new[] { Activate(59852) });
        Assert.IsTrue(b1[0].Hand.Any(c => c.Code == 79902));
        Assert.IsTrue(b1[0].Removed.Any(c => c.Code == 159850));

        Play("m(59853,0) g(159850) ex(59850) d(38033121)", new[] { Activate(59853) },
            verify: @"local dmg=Duel.GetFieldCard(0,LOCATION_MZONE,1)
assert(dmg and dmg:IsCode(38033121) and dmg:GetAttack()==0 and dmg:GetDefense()==0 and dmg:IsDisabled())");
    }

    [Test]
    public static void MistressOfSuccubusMagiaSummonsAndRecoversBanished()
    {
        string tenNectars = string.Concat(Enumerable.Repeat("g(159850) ", 10));
        var b = Play("f(79900) m(59850,0) ex(59854) rm(79902) " + tenNectars,
            new Func<OcgPrompt, OcgReply>[] { SpSummon(59854), Activate(59854) },
            notices: new[] { "duel:59854:summon_magia", "duel:59854:price" },
            verify: @"local mag=Duel.GetFieldCard(0,LOCATION_MZONE,0)
assert(mag and mag:IsCode(59854) and mag:IsRace(RACE_FIEND))
assert(mag:GetAttack()==6900, 'Expected 2500 + 11*400 = 6900, got '..mag:GetAttack())");
        Assert.AreEqual(3500, b[0].LP);
        Assert.IsTrue(b[0].Hand.Any(c => c.Code == 79902));
    }

    [Test]
    public static void QuickPlaySpellsGenerateNectarAndTriggerEvents()
    {
        var b1 = Play("m(59850,0) h(79902) s(79905,0,1)",
            new[] { Activate(79902) }, yes: true,
            notices: new[] { "duel:79902:paizuri" });
        Assert.AreEqual(7700, b1[0].LP);
        Assert.IsTrue(b1[1].Grave.Any(c => c.Code == 79905));

        var b2 = Play("m(59850,0) h(79903) m(38033121,0,1)",
            new[] { Activate(79903) }, yes: true,
            notices: new[] { "duel:79903:blowjob" },
            verify: @"local opp=Duel.GetFieldCard(1,LOCATION_MZONE,0)
assert(opp and opp:GetAttack()==1400)");
        Assert.AreEqual(7800, b2[0].LP);

        var b3 = Play("m(59850,0) h(79904) m(38033121,0,1)",
            new[] { Activate(79904) }, yes: true,
            notices: new[] { "duel:79904:kisshame" },
            verify: @"local opp=Duel.GetFieldCard(1,LOCATION_MZONE,0)
assert(opp and opp:IsDisabled())");
        Assert.AreEqual(9000, b3[0].LP);
    }

    [Test]
    public static void ExpandPreventsLpLossWithThreeSuccubusGirls()
    {
        var b = Play("m(59850,0) m(59851,1) m(59852,2) g(159850) h(79905) d(38033121,1) d(56132807,1)",
            new Func<OcgPrompt, OcgReply>[] { Activate(79905), End },
            yes: false,
            notices: new[] { "duel:79905:expand", "duel:59850:price", "duel:59851:price", "duel:59852:price" });
        // 8000 + 100 (1 Nectar in GY while 79905 is resolving on field) + 900 (3 monsters * 300) = 9000, and 0 LP lost in End Phase!
        Assert.AreEqual(9000, b[0].LP);
        Assert.AreEqual(4, b[0].Grave.Count(c => c.Code == 159850));
    }

    [Test]
    public static void BlackPheromoneAndMagicCoffinResolveAndTrigger()
    {
        var b1 = Play("h(99625) d(38033121,1) d(56132807,1)",
            new Func<OcgPrompt, OcgReply>[] { Activate(99625), End },
            notices: new[] { "duel:99625:pheromone" });
        Assert.AreEqual(7500, b1[0].LP);
        Assert.IsTrue(b1[0].Grave.Any(c => c.Code == 99625));
        Assert.IsTrue(b1[0].Grave.Any(c => c.Code == 159850));

        var b2 = Play("m(59850,0) s(99626,0) d(38033121,1) d(56132807,1)",
            new Func<OcgPrompt, OcgReply>[] { Activate(99626), End },
            yes: false,
            notices: new[] { "duel:99626:coffin_start", "duel:59850:price", "duel:99626:coffin_end" });
        // 8000 - 500 (returned 59850 End Phase price) - 1000 (99626 coffin_end) = 6500; 1 + 3 = 4 Nectars
        Assert.AreEqual(6500, b2[0].LP);
        Assert.AreEqual(4, b2[0].Grave.Count(c => c.Code == 159850));
        Assert.IsTrue(b2[0].MZone.Any(c => c?.Code == 59850));
    }

    [Test]
    public static void SuccubusGirlPresetPlayout()
    {
        WithCatalog(() =>
        {
            var deck = JObject.Parse(File.ReadAllText(Path.Combine(Mod, "Presets", "Decks", "ERAOCG", "EraSuccubusGirl.json")));
            uint[] Read(string zone) => deck[zone].SelectMany(r => Enumerable.Repeat((uint)r["id"], (int)r["copies"])).ToArray();
            var main = Read("main");
            var extra = Read("extra");
            EraCatalogChecks.CheckPresetSize(main.Length, extra.Length, "EraSuccubusGirl");
            CollectionAssert.IsSubsetOf(new uint[] { 79900, 79901, 79902, 79903, 79904, 79905, 99625, 99626 }, main);
            CollectionAssert.IsSubsetOf(new uint[] { 59850, 59851, 59852, 59853, 59854 }, extra);
            var ids = main.Concat(extra).Distinct().ToArray();
            foreach (uint id in ids) Assert.IsTrue(OcgDuelHost.Supports(id), id.ToString());
            using var host = new OcgDuelHost(59850, new[] { main, main.ToArray() }, new[] { extra, extra.ToArray() },
                0, true, true, genders: OcgDuelHost.GenderTable(ids, null));
            host.StageNotified += (key, seat, values) =>
            {
                if (key.StartsWith("duel:5985", StringComparison.Ordinal)
                    || key.StartsWith("duel:7990", StringComparison.Ordinal)
                    || key.StartsWith("duel:9962", StringComparison.Ordinal))
                    EraEventChecks.AssertDuelNotifyMatchesComPolarity(key,
                        values.Length > 0 ? values[0] : 0, values.Length > 4 ? values[4] : 0);
            };
            host.Level[0] = host.Level[1] = OcgBotLevel.Simple;
            for (int step = 0; step < 2500 && !host.Finished; step++) host.Step();
            Assert.IsNull(host.Error, host.Error);
            Assert.IsTrue(host.Finished, "EraSuccubusGirl mirror duel did not finish");
        });
    }
}
