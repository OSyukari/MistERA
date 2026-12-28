using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public static class OcgTripAromaChecks
{
    static readonly string Root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
    static readonly string Mod = Path.Combine(Root, "Mods", "OcgScriptsEra");
    static readonly string OcgMod = Path.Combine(Root, "Mods", "OcgScripts");

    static void WithCatalog(Action check)
    {
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "eraocg_archetypes.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraTripAroma.json")));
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
EraGenderTable={[39800]=1,[39801]=1,[39802]=1,[39803]=2,[39804]=2,[39807]=1,[59800]=1,[59801]=1,[59802]=1,[59803]=1}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function m(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_MZONE,seq or 0,pos or POS_FACEUP_ATTACK,true) end
local function s(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,seq or 0,pos or POS_FACEUP,true) end
local function fz(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,5,POS_FACEUP,true) end
local function g(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_GRAVE,0,POS_FACEUP,true) end
local function d(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_DECK,0,POS_FACEDOWN) end
local function h(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_HAND,0,POS_FACEUP) end
local function ex(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_EXTRA,0,POS_FACEDOWN) end
local function aphro(tc,n) tc:EnableCounterPermit(COUNTER_APHRODISIAC,LOCATION_ONFIELD) tc:AddCounter(COUNTER_APHRODISIAC,n or 1) end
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
        Assert.GreaterOrEqual(i, 0, "Normal Summon " + code);
        return p.Summon(i);
    };

    static Func<OcgPrompt, OcgReply> SpSummon(uint code) => p =>
    {
        int i = p.SpSummonable.FindIndex(c => c.Code == code);
        Assert.GreaterOrEqual(i, 0, "Special Summon " + code);
        return p.SpSummon(i);
    };

    static OcgReply EndPhase(OcgPrompt p) => p.EndPhase();
    static OcgReply Battle(OcgPrompt p) => p.BattlePhase();
    static OcgReply Attack(OcgPrompt p)
    {
        Assert.Greater(p.Attackers.Count, 0, "No attackers");
        return p.Attack(0);
    }

    static OcgPlayerBoard[] Play(string setup, Func<OcgPrompt, OcgReply>[] commands,
        uint trigger = 0, uint pick = 0, string[] notices = null, string verify = null,
        Action<OcgPrompt> final = null, bool yes = true, int selectCount = 0,
        params string[] extraCatalogs)
    {
        const string name = "triparoma_scenario.lua";
        var board = new OcgBoard();
        var received = new List<string>();
        WithCatalog(() =>
        {
            foreach (string catalog in extraCatalogs)
                OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", catalog)));
            OcgLibrary.SetVirtualScript(name, Setup + setup + "\nDebug.ReloadFieldEnd()");
            try
            {
                using var duel = OcgDuel.Create(39800);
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
                            if (key.StartsWith("duel:", StringComparison.Ordinal) &&
                                !key.StartsWith("duel:0:", StringComparison.Ordinal))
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
                            {
                                int forced = p.Activatable.FindIndex(a => a.Forced);
                                if (forced >= 0)
                                    duel.Respond(p.Chain(forced));
                                else if (command > 0 && trigger != 0 && p.Activatable.Exists(a => a.Card.Code == trigger))
                                    duel.Respond(p.Chain(p.Activatable.FindIndex(a => a.Card.Code == trigger)));
                                else
                                    duel.Respond(p.Pass());
                            }
                            else if (p.Kind == OcgPromptKind.YesNo || p.Kind == OcgPromptKind.EffectYesNo)
                                duel.Respond(yes ? p.Yes() : p.No());
                            else if (p.Kind == OcgPromptKind.SelectCard && selectCount > 0 && p.Min <= selectCount && selectCount <= p.Max)
                                duel.Respond(p.Select(Enumerable.Range(0, selectCount).ToArray()));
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
    public static void Rosemary39800_RevivesArousesPlacesAndHealsOnEndPhase()
    {
        var b = Play("m(39800) g(39801) m(58569561,0,1)", new[] { Activate(39800) },
            notices: new[] { "duel:39800:arouse" },
            verify: @"local tc=Duel.GetFieldCard(1,LOCATION_MZONE,0)
assert(tc and tc:GetCounter(COUNTER_APHRODISIAC)==1 and Era.IsAroused(tc))");
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 39801));

        var b2 = Play("g(39800) m(58569561,0,1) d(39800) d(39800,1)",
            new Func<OcgPrompt, OcgReply>[] { Activate(39800), EndPhase },
            notices: new[] { "duel:39800:bloom", "duel:39800:endPhase" });
        Assert.IsTrue(b2[1].SZone.Any(c => c?.Code == 39800 && c.FaceUp));
        Assert.AreEqual(7600, b2[0].LP, "Paid 800 LP then healed 400 LP for 1 Aphrodisiac Counter");
    }

    [Test]
    public static void Jasmine39801_RecruitsOnSummonAndHealsFromPlayerCounter()
    {
        var b = Play("h(39801) d(39803) m(58569561,0,1)", new[] { Summon(39801) }, trigger: 39801,
            notices: new[] { "duel:39801:arouse" });
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 39803));

        var b2 = Play("g(39801) d(39800) d(39800,1)",
            new Func<OcgPrompt, OcgReply>[] { Activate(39801), EndPhase },
            notices: new[] { "duel:39801:bloom", "duel:39801:endPhase" });
        Assert.IsTrue(b2[1].SZone.Any(c => c?.Code == 39801 && c.FaceUp));
        Assert.AreEqual(7400, b2[0].LP, "Paid 800 LP then healed 200 LP for 1 player Aphrodisiac Counter");
    }

    [Test]
    public static void Marjoram39802_SummonsSelfAndLv1AndReducesLevelInSZone()
    {
        var b = Play("m(39800) h(39802) d(39807) m(58569561,0,1)", new[] { Activate(39802) },
            notices: new[] { "duel:39802:arouse" });
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 39802));
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 39807));

        Play("g(39802) local tc=m(58569561,0,1) aphro(tc,1)", new[] { Activate(39802) },
            notices: new[] { "duel:39802:bloom" },
            verify: @"local tc=Duel.GetFieldCard(1,LOCATION_MZONE,0)
assert(tc:GetLevel()==3, 'Level 4 reduced to 3, got '..tc:GetLevel())");
    }

    [Test]
    public static void Cananga39803_SearchesOnGyAndBurnsOnEndPhase()
    {
        var b = Play("g(39803) d(39800) d(39800,1)",
            new Func<OcgPrompt, OcgReply>[] { Activate(39803), EndPhase },
            notices: new[] { "duel:39803:bloom", "duel:39803:endPhase" });
        Assert.IsTrue(b[1].SZone.Any(c => c?.Code == 39803 && c.FaceUp));
        Assert.AreEqual(7900, b[1].LP, "Opponent took 100 damage for 1 player Aphrodisiac Counter");
    }

    [Test]
    public static void CrossArchetypeLimitsAreIndependent()
    {
        // Nepenthes ② used to share 39570 + 100 with Alluring Vampire Lady ①.
        // Leave a second Vampire, another discard and a legal deck target after both resolve.
        const string setup = "m(39570) h(39670) h(39670) h(58569561) h(58569561) d(39570) d(39570)";
        foreach (bool nepenthesFirst in new[] { true, false })
        {
            var b = Play(setup, nepenthesFirst
                ? new[] { Activate(39570), Activate(39670) }
                : new[] { Activate(39670), Activate(39570) },
                pick: 58569561,
                final: p => Assert.IsFalse(p.Activatable.Exists(a => a.Card.Code == 39570 || a.Card.Code == 39670),
                    "Each effect must still be limited to one use per name"),
                extraCatalogs: new[] { "EraTraptrix.json", "EraGeneric.json" })[0];
            CollectionAssert.AreEquivalent(new uint[] { 39570, 39670, 58569561 }, b.Grave.Select(c => c.Code));
            Assert.AreEqual(1, b.Deck.Count);
            Assert.AreEqual(1, b.Hand.Count(c => c.Code == 39670));
        }
    }

    [Test]
    public static void LaurelFusionAndCanangaPlacementWorkInEitherOrder()
    {
        const string setup = "m(39804) s(39800,0,0) ex(59800) g(39803)";
        foreach (bool fusionFirst in new[] { true, false })
        {
            var b = Play(setup, fusionFirst
                ? new[] { Activate(39804), Activate(39803) }
                : new[] { Activate(39803), Activate(39804) },
                final: p => Assert.IsFalse(p.Activatable.Exists(a => a.Card.Code == 39804),
                    "Laurel cannot place itself on turn 1"));
            Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 59800));
            Assert.IsTrue(b[1].SZone.Any(c => c?.Code == 39803 && c.FaceUp));
            Assert.AreEqual(7200, b[0].LP);
        }
    }

    [Test]
    public static void CanangaPlacementIsOncePerNameEvenAfterRemovalAndResetsNextTurn()
    {
        var b = Play("m(59800) g(39803) g(39803) d(58569561) d(58569561,1)",
            new Func<OcgPrompt, OcgReply>[] {
                Activate(39803), Activate(59800),
                p => {
                    Assert.IsFalse(p.Activatable.Exists(a => a.Card.Code == 39803),
                        "Neither copy can place itself again after Magnolia clears the zone");
                    return p.EndPhase();
                },
                EndPhase, Activate(39803)
            });
        Assert.AreEqual(6400, b[0].LP);
        Assert.AreEqual(1, b[0].Grave.Count(c => c.Code == 39803));
        Assert.IsTrue(b[1].SZone.Any(c => c?.Code == 39803 && c.FaceUp));
    }

    [Test]
    public static void Laurel39804_FusesFromSZoneAndDrawsOnSpellActivation()
    {
        var b = Play("m(39804) s(39800,0,0) ex(59800)", new[] { Activate(39804) },
            notices: new[] { "duel:39804:arouse" });
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 59800));
        Assert.AreEqual(2, b[0].Grave.Count);

        var b2 = Play("s(39804,0,0) h(79800) d(39800) d(39801) d(39800,1)",
            new[] { Activate(79800) }, yes: false,
            notices: new[] { "duel:39804:spellDraw" });
        Assert.AreEqual(1, b2[0].Hand.Count);
        Assert.AreEqual(1, b2[1].Hand.Count);
    }

    [Test]
    public static void Rosalina39807_TributesToRecruitAndBanishesToFoolish()
    {
        var b = Play("m(39807) d(39800) m(58569561,0,1)", new[] { Activate(39807) },
            notices: new[] { "duel:39807:arouse" });
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 39800));
        Assert.AreEqual(39807, b[0].Grave.Single().Code);

        var b2 = Play("g(39807) d(39803)", new[] { Activate(39807) }, trigger: 39803);
        Assert.AreEqual(39807, b2[0].Removed.Single().Code);
        Assert.AreEqual(39803, b2[0].Grave.Single().Code);
    }

    [Test]
    public static void Magnolia59800_SendsSpellTrapAndNegatesByTributingAphrodisiacMonster()
    {
        var b = Play("m(59800) s(79800,0,1)", new[] { Activate(59800) },
            notices: new[] { "duel:59800:arouse" });
        Assert.AreEqual(79800, b[1].Grave.Single().Code);

        var b2 = Play("m(59800,0,1) local tc=m(39800,0,0) aphro(tc,1) h(79800)",
            new[] { Activate(79800) }, trigger: 59800,
            notices: new[] { "duel:59800:negate" });
        Assert.IsNull(b2[0].SZone[5], "Trip Aroma Forest negated and destroyed");
        Assert.IsTrue(b2[0].Grave.Any(c => c.Code == 39800));
        Assert.IsTrue(b2[0].Grave.Any(c => c.Code == 79800));
    }

    [Test]
    public static void SynchroRosemary59801_SearchesArousesOppSummonAndBuffsAroma()
    {
        var b = Play("m(39807) m(39800,1) ex(59801) d(79800)",
            new[] { SpSummon(59801) }, trigger: 59801,
            notices: new[] { "duel:59801:arouse" });
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 59801));
        Assert.AreEqual(79800, b[0].Hand.Single().Code);

        var b2 = Play("m(59801,0,1) h(39800)", new[] { Summon(39800) },
            notices: new[] { "duel:59801:summonArouse" });
        Assert.AreEqual(2200, b2[1].MZone[0].Attack, "2000 + 200 for 1 opp monster with Aphrodisiac Counter");
    }

    [Test]
    public static void SweetMarjoram59802_EqualizesLpToSearchAndGainsLpOnBattleDamage()
    {
        var b = Play("Debug.SetPlayerInfo(0,18000,0,0) m(59802) d(79801)",
            new[] { Activate(59802) },
            notices: new[] { "duel:59802:arouse" });
        Assert.AreEqual(18000, b[1].LP);
        Assert.AreEqual(79801, b[0].Hand.Single().Code);
        Assert.AreEqual(2300, b[0].MZone[0].Attack, "2200 + 100 for 1 player Aphrodisiac Counter");

        var b2 = Play("m(59802)", new Func<OcgPrompt, OcgReply>[] { Battle, Attack },
            notices: new[] { "duel:59802:attack_direct", "duel:59802:drain" });
        Assert.AreEqual(5800, b2[1].LP);
        Assert.AreEqual(10200, b2[0].LP, "Gained 2200 LP from Aroma battle damage");
    }

    [Test]
    public static void LinkJasmine59803_QuickRevivesAndLocksAphrodisiacMonsters()
    {
        var b = Play("m(59803) g(39800) m(58569561,0,1)", new[] { Activate(59803) },
            notices: new[] { "duel:59803:arouse" },
            verify: @"local tc=Duel.GetFieldCard(1,LOCATION_MZONE,0)
assert(tc:GetCounter(COUNTER_APHRODISIAC)==1 and tc:IsDisabled())");
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 39800));
    }

    [Test]
    public static void Forest79800_SearchesArousesNonAromasAndWeakensToAttackPosition()
    {
        var b = Play("h(79800) d(39800) m(39801) m(4991081,0,1,POS_FACEUP_DEFENSE) d(39800,1)",
            new Func<OcgPrompt, OcgReply>[] { Activate(79800), EndPhase },
            yes: true, notices: new[] { "duel:79800:endPhase" });
        Assert.AreEqual(79800, b[0].SZone[5].Code);
        Assert.AreEqual(39800, b[0].Hand.Single().Code);
        Assert.AreEqual(1200, b[1].MZone[0].Attack, "2000 - 800 ATK from Trip Aroma Forest");
    }

    [Test]
    public static void Blooming79801_SummonsTwoTripAromasAndRecyclesFourPlants()
    {
        var b = Play("h(79801) m(39807) d(39800) d(39803)", new[] { Activate(79801) }, selectCount: 2);
        Assert.AreEqual(2, b[0].MZone.Count(c => c != null));
        Assert.IsTrue(b[0].Grave.Any(c => c.Code == 79801));

        var b2 = Play("g(79801) g(39800) g(39801) g(39802) g(39803) d(39804)",
            new[] { Activate(79801) }, selectCount: 4);
        Assert.AreEqual(79801, b2[0].Removed.Single().Code);
        Assert.AreEqual(1, b2[0].Hand.Count);
        Assert.AreEqual(4, b2[0].Deck.Count);
    }

    [Test]
    public static void Pollination99800_TributesOppAphrodisiacMonsterAndResetsFromGy()
    {
        var b = Play("s(99800,0,0,POS_FACEDOWN) local tc=m(58569561,0,1) aphro(tc,1) d(39800)",
            new[] { Activate(99800) });
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 39800));
        Assert.AreEqual(58569561, b[1].Grave.Single().Code);

        var b2 = Play("g(99800) local tc=m(58569561,0,1) aphro(tc,1)",
            new[] { Activate(99800) });
        Assert.IsTrue(b2[0].SZone.Any(c => c?.Code == 99800 && !c.FaceUp));
    }

    [Test]
    public static void TripAromaPresetPlayout()
    {
        WithCatalog(() =>
        {
            var deck = JObject.Parse(File.ReadAllText(Path.Combine(Mod, "Presets", "Decks", "ERAOCG", "EraTripAroma.json")));
            uint[] Read(string zone) => deck[zone].SelectMany(r => Enumerable.Repeat((uint)r["id"], (int)r["copies"])).ToArray();
            var main = Read("main");
            var extra = Read("extra");
            EraCatalogChecks.CheckPresetSize(main.Length, extra.Length, "EraTripAroma");
            CollectionAssert.IsSubsetOf(new uint[] { 39800, 39801, 39802, 39803, 39804, 39807, 79800, 79801, 99800 }, main);
            CollectionAssert.IsSubsetOf(new uint[] { 59800, 59801, 59802, 59803 }, extra);
            var ids = main.Concat(extra).Distinct().ToArray();
            foreach (uint id in ids) Assert.IsTrue(OcgDuelHost.Supports(id), id.ToString());
            using var host = new OcgDuelHost(39800, new[] { main, main.ToArray() }, new[] { extra, extra.ToArray() },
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
            Assert.IsTrue(host.Finished, "TripAroma mirror duel did not finish");
        });
    }
}
