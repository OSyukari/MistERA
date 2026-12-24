using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public static class OcgSabbatriceChecks
{
    static readonly string Root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
    static readonly string Mod = Path.Combine(Root, "Mods", "OcgScriptsEra");

    static void WithCatalog(Action check)
    {
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        foreach (string module in new[] { "EraSabbatrice", "EraCrysisters" })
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
EraGenderTable={[39850]=1,[39851]=1,[39852]=1,[39853]=1,[39854]=1,[39855]=1,
[59820]=1,[59821]=1,[59822]=1,[59823]=1,[179820]=1,[39780]=1,[39781]=1,[39782]=1}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function m(id,seq,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_MZONE,seq or 0,POS_FACEUP_ATTACK,true) end
local function g(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_GRAVE,0,POS_FACEUP,true) end
local function r(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_REMOVED,0,POS_FACEUP,true) end
local function d(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_DECK,0,POS_FACEDOWN) end
local function h(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_HAND,0,POS_FACEUP) end
local function f(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,5,POS_FACEUP,true) end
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
    static OcgReply End(OcgPrompt p) => p.EndPhase();
    static OcgReply Attack(OcgPrompt p)
    {
        Assert.GreaterOrEqual(p.Attackers.Count, 1);
        return p.Attack(0);
    }

    static OcgPlayerBoard[] Play(string setup, Func<OcgPrompt, OcgReply>[] commands,
        uint trigger = 0, uint pick = 0, string[] notices = null, string verify = null,
        Action<OcgPrompt> final = null, bool yes = true)
    {
        const string name = "sabbatrice_scenario.lua";
        var board = new OcgBoard();
        var received = new List<string>();
        WithCatalog(() =>
        {
            OcgLibrary.SetVirtualScript(name, Setup + setup + "\nDebug.ReloadFieldEnd()");
            try
            {
                using var duel = OcgDuel.Create(39850);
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
                            if (key.StartsWith("duel:", StringComparison.Ordinal) && !key.StartsWith("duel:0:", StringComparison.Ordinal))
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
                                    CollectionAssert.AreEqual(notices ?? Array.Empty<string>(), received, setup);
                                    return;
                                }
                                duel.Respond(commands[command++](p));
                            }
                            else if (p.Kind == OcgPromptKind.SelectChain)
                            {
                                int forced = p.Activatable.FindIndex(a => a.Forced);
                                int idx = forced >= 0 ? forced
                                    : (command > 0 && trigger != 0)
                                        ? p.Activatable.FindIndex(a => a.Card.Code == trigger)
                                        : -1;
                                duel.Respond(idx >= 0 ? p.Chain(idx) : p.Pass());
                            }
                            else if (p.Kind == OcgPromptKind.YesNo || p.Kind == OcgPromptKind.EffectYesNo)
                                duel.Respond(yes ? p.Yes() : p.No());
                            else if (p.Kind == OcgPromptKind.SelectCard && pick != 0 && p.Cards.Exists(c => c.Card.Code == pick))
                                duel.Respond(p.Select(new[] { p.Cards.FindIndex(c => c.Card.Code == pick) }));
                            else
                                duel.Respond(OcgSimpleBot.Choose(p, 0, 0, null));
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
    public static void NoviceMaidenLilyDiscardsAndBanishesToRevive()
    {
        var b = Play("h(39850) g(39854) g(39853)", new[] { Activate(39850), Activate(39850) }, pick: 39854)[0];
        Assert.IsTrue(b.Removed.Any(c => c.Code == 39850));
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 39854));
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 39853));
    }

    [Test]
    public static void MaidenLilyTributesToRecruitAndReturnsHandToRevive()
    {
        var b = Play("m(39851) d(39854) h(79822)", new[] { Activate(39851), Activate(39851) })[0];
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 39854));
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 39851));
        Assert.IsEmpty(b.Hand);
        Assert.IsTrue(b.Deck.Any(c => c.Code == 79822));
    }

    [Test]
    public static void MaidenKnightPlacesCounterSpecialSummonsAndRecruits()
    {
        var b = Play("h(39852) m(39780,0,1) d(39851)", new[] { Activate(39852) }, trigger: 39852,
            verify: @"local tc=Duel.GetFieldCard(1,LOCATION_MZONE,0)
assert(tc and tc:GetCounter(0x1e0b)==1)")[0];
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 39852));
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 39851));
    }

    [Test]
    public static void MaidenScoutSearchesAndEndPhaseRecycles()
    {
        var b = Play("h(39853) d(39851) d(79820) g(39850) g(39852)",
            new Func<OcgPrompt, OcgReply>[] { Activate(39853), End }, trigger: 39853)[0];
        Assert.AreEqual(7500, b.LP);
        Assert.IsTrue(b.Hand.Any(c => c.Code == 39851));
        Assert.AreEqual(2, b.Hand.Count);
        Assert.IsEmpty(b.Grave);
    }

    [Test]
    public static void BelieverSpecialSummonsSearchesAndArousesSelf()
    {
        var b = Play("h(39854) m(39780,0,1) d(79821)", new[] { Activate(39854) }, trigger: 39854,
            verify: @"local tc=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_MZONE,0,nil,39854)
assert(tc and tc:GetCounter(0x1e0b)==1 and Era.IsAroused(tc) and tc:IsHasEffect(EFFECT_ERA_TOUCH))")[0];
        Assert.IsTrue(b.Hand.Any(c => c.Code == 79821));
    }

    [Test]
    public static void FallenSaintSeravieSearchesCrysisterSpellAndMarksAsMaterial()
    {
        var b = Play("h(39855) d(79781) m(39851) ex(59822) m(39780,0,1)",
            new Func<OcgPrompt, OcgReply>[] { p => p.Summon(0), SpSummon(59822) }, trigger: 39855,
            verify: @"local tc=Duel.GetFieldCard(1,LOCATION_MZONE,0)
assert(tc and tc:GetCounter(0x1e0b)==1 and Era.IsAroused(tc) and tc:IsHasEffect(EFFECT_ERA_TOUCH))")[0];
        Assert.IsTrue(b.Hand.Any(c => c.Code == 79781));
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 59822));
    }

    [Test]
    public static void LilithLinkSummonRevivesNegatesAndProtectsSelf()
    {
        var b = Play("m(59822,0) m(39854,1) ex(59820) g(39851)",
            new Func<OcgPrompt, OcgReply>[] { SpSummon(59820), Activate(59820) }, pick: 39851,
            verify: @"local lilith=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_MZONE,0,nil,59820)
assert(lilith and lilith:IsHasEffect(EFFECT_CANNOT_BE_BATTLE_TARGET) and lilith:IsHasEffect(EFFECT_CANNOT_BE_EFFECT_TARGET))")[0];
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 59820));
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 39851));
    }

    [Test]
    public static void PopeSeravieProtectsFeastAndSummonsGenderedMonster()
    {
        var b = Play("m(59821) f(79821) d(39780)", new[] { Activate(59821) },
            verify: @"local feast=Duel.GetFieldCard(0,LOCATION_SZONE,5)
assert(feast and feast:IsHasEffect(EFFECT_CANNOT_BE_EFFECT_TARGET) and feast:IsHasEffect(EFFECT_INDESTRUCTABLE_EFFECT))
local tc=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_MZONE,0,nil,39780)
assert(tc and tc:GetCounter(0x1e0b)==1 and Era.IsAroused(tc) and tc:IsHasEffect(EFFECT_ERA_TOUCH))")[0];
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 39780));
        Assert.AreEqual(79821u, b.SZone[5].Code);
    }

    [Test]
    public static void LauraDestroysGenderedBattleTargetAndGainsStats()
    {
        var b = Play("m(59822) m(39780,0,1)", new Func<OcgPrompt, OcgReply>[] { Battle, Attack }, trigger: 59822,
            verify: @"local c=Duel.GetFieldCard(0,LOCATION_MZONE,0)
assert(c and c:GetCounter(0x1e0b)==1 and c:GetAttack()==2000 and c:GetDefense()==1000)");
        Assert.AreEqual(8000, b[1].LP);
        Assert.IsTrue(b[1].Grave.Any(c => c.Code == 39780));
    }

    [Test]
    public static void SitriMarksAndLocksOpponentMonsters()
    {
        var b = Play("m(59823) m(39780,0,1)", new[] { Activate(59823) },
            verify: @"local tc=Duel.GetFieldCard(1,LOCATION_MZONE,0)
assert(tc and tc:GetCounter(0x1e0b)==1 and Era.IsAroused(tc)
and tc:IsHasEffect(EFFECT_CANNOT_ATTACK) and tc:IsHasEffect(EFFECT_CANNOT_TRIGGER)
and tc:IsHasEffect(EFFECT_DISABLE) and tc:IsHasEffect(EFFECT_INDESTRUCTABLE_BATTLE)
and tc:IsHasEffect(EFFECT_CANNOT_CHANGE_POSITION))");
        Assert.IsTrue(b[1].MZone.Any(c => c?.Code == 39780));
    }

    [Test]
    public static void OfferingSpawnsTunerTokenAndBanishesToRevive()
    {
        var b = Play("h(79820) g(39854)", new[] { Activate(79820), Activate(79820) },
            verify: @"local tk=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_MZONE,0,nil,179820)
assert(tk and tk:IsType(TYPE_TOKEN) and tk:IsType(TYPE_TUNER) and tk:GetLevel()==2 and Era.IsFemale(tk))")[0];
        Assert.IsTrue(b.Removed.Any(c => c.Code == 79820));
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 179820));
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 39854));
    }

    [Test]
    public static void FeastSearchesBuffsRecyclesAndTriggersEndPhaseMist()
    {
        var b = Play("h(79821) d(39851) d(39852) m(39854) m(39780,0,1) d(39850,1) g(39850) g(39853) r(79820)",
            new Func<OcgPrompt, OcgReply>[] { Activate(79821), Activate(79821), End },
            notices: new[] { "duel:79821:endPhase" },
            verify: @"local opp=Duel.GetFieldCard(1,LOCATION_MZONE,0)
assert(opp and opp:GetCounter(0x1e0b)==1 and Era.IsAroused(opp) and opp:IsHasEffect(EFFECT_ERA_TOUCH))
local sb=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_MZONE,0,nil,39854)
assert(sb and sb:GetAttack()==600 and sb:IsHasEffect(EFFECT_PIERCE))");
        Assert.AreEqual(79821u, b[0].SZone[5].Code);
        Assert.AreEqual(2, b[0].Hand.Count);
    }

    [Test]
    public static void InvitationSearchesAndQuickLocksFromGrave()
    {
        var b = Play("h(79822) d(39850) m(39780,0,1)", new[] { Activate(79822), Activate(79822) },
            verify: @"local tc=Duel.GetFieldCard(1,LOCATION_MZONE,0)
assert(tc and tc:GetCounter(0x1e0b)==1 and Era.IsAroused(tc)
and tc:GetAttack()==0 and tc:GetDefense()==0
and tc:IsHasEffect(EFFECT_CANNOT_TRIGGER) and tc:IsHasEffect(EFFECT_INDESTRUCTABLE_BATTLE)
and tc:IsHasEffect(EFFECT_CANNOT_CHANGE_POSITION))")[0];
        Assert.IsTrue(b.Hand.Any(c => c.Code == 39850));
        Assert.IsTrue(b.Removed.Any(c => c.Code == 79822));
    }

    [Test]
    public static void SabbatricePresetPlayout()
    {
        WithCatalog(() =>
        {
            var deck = JObject.Parse(File.ReadAllText(Path.Combine(Mod, "Presets", "Decks", "ERAOCG", "EraSabbatrice.json")));
            uint[] Read(string zone) => deck[zone].SelectMany(r => Enumerable.Repeat((uint)r["id"], (int)r["copies"])).ToArray();
            var main = Read("main");
            var extra = Read("extra");
            EraCatalogChecks.CheckPresetSize(main.Length, extra.Length, "EraSabbatrice");
            CollectionAssert.IsSubsetOf(new uint[] { 39850, 39851, 39852, 39853, 39854, 39855, 79820, 79821, 79822 }, main);
            CollectionAssert.IsSubsetOf(new uint[] { 59820, 59821, 59822, 59823 }, extra);
            var ids = main.Concat(extra).Distinct().ToArray();
            foreach (uint id in ids) Assert.IsTrue(OcgDuelHost.Supports(id), id.ToString());
            using var host = new OcgDuelHost(39850, new[] { main, main.ToArray() }, new[] { extra, extra.ToArray() },
                0, true, true, genders: OcgDuelHost.GenderTable(ids, null));
            host.StageNotified += (key, seat, values) =>
            {
                if (key.StartsWith("duel:79821:", StringComparison.Ordinal))
                    EraEventChecks.AssertDuelNotifyMatchesComPolarity(key,
                        values.Length > 0 ? values[0] : 0, values.Length > 4 ? values[4] : 0);
            };
            host.Level[0] = host.Level[1] = OcgBotLevel.Simple;
            for (int step = 0; step < 2500 && !host.Finished; step++) host.Step();
            Assert.IsNull(host.Error, host.Error);
            Assert.IsTrue(host.Finished, "Sabbatrice mirror duel did not finish");
        });
    }
}
