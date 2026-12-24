using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public static class OcgOrcChecks
{
    static readonly string Root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
    static readonly string Mod = Path.Combine(Root, "Mods", "OcgScriptsEra");

    static void WithCatalog(Action check)
    {
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        foreach (string module in new[] { "EraOrc", "EraGeneric", "EraSlime" })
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
EraGenderTable={[39920]=2,[39921]=2,[39922]=2,[39923]=2,[39757]=1,[39758]=1}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function m(id,seq,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_MZONE,seq or 0,POS_FACEUP_ATTACK,true) end
local function g(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_GRAVE,0,POS_FACEUP,true) end
local function d(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_DECK,0,POS_FACEDOWN) end
local function h(id) return Debug.AddCard(id,0,0,LOCATION_HAND,0,POS_FACEUP) end
local function boss() return Debug.AddCard(39923,0,0,LOCATION_EXTRA,0,POS_FACEDOWN) end
";

    static Func<OcgPrompt,OcgReply> Activate(uint code) => p =>
    {
        int i = p.Activatable.FindIndex(a => a.Card.Code == code);
        Assert.GreaterOrEqual(i, 0, "Activation " + code);
        return p.Activate(i);
    };

    static OcgReply Battle(OcgPrompt p) => p.BattlePhase();
    static OcgReply Attack(OcgPrompt p)
    {
        Assert.AreEqual(1, p.Attackers.Count);
        return p.Attack(0);
    }

    // Feed only the prescribed main/battle commands. Optional chains require an explicit
    // card so that Quick Effects don't fire during an unrelated test's response window.
    static OcgPlayerBoard[] Play(string setup, Func<OcgPrompt,OcgReply>[] commands,
        uint trigger = 0, uint pick = 0, string[] notices = null, string verify = null,
        Action<OcgPrompt> final = null, bool takeTwo = false)
    {
        const string name = "orc_scenario.lua";
        var board = new OcgBoard();
        var received = new List<string>();
        bool AcceptChain(OcgActivation a) => a.Card.Code == trigger &&
            a.Description != 39922 * 16 + 2; // never fight instead of doubling ATK on entering Battle Phase
        WithCatalog(() =>
        {
            OcgLibrary.SetVirtualScript(name, Setup + setup + "\nDebug.ReloadFieldEnd()");
            try
            {
                using var duel = OcgDuel.Create(39920);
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
                                Assert.AreEqual(0, seat, key);
                                Assert.AreEqual(1, values[2], key);
                                Assert.AreEqual(1, values[3], "Opponent owns the selected body");
                                Assert.AreEqual(39757, values[4], key);
                                Assert.AreEqual(int.Parse(key.Split(':')[1]), values[0], key);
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
                            else if (p.Kind == OcgPromptKind.SelectChain && command > 0 && trigger != 0 &&
                                     p.Activatable.Exists(AcceptChain))
                                duel.Respond(p.Chain(p.Activatable.FindIndex(AcceptChain)));
                            else if (p.Kind == OcgPromptKind.SelectCard && takeTwo && p.Max == 2)
                                duel.Respond(p.Select(new[] { 0, 1 }));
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
    public static void ClubDestroysAndBurnsOnce()
    {
        var b = Play("m(39920) m(39757,0,1)", new[] { Activate(39920) }, pick:39757,
            notices:new[] { "duel:39920:destroy" },
            final:p => Assert.IsFalse(p.Activatable.Exists(a => a.Card.Code == 39920)));
        Assert.AreEqual(7000, b[1].LP);
        Assert.AreEqual(39757, b[1].Grave.Single().Code);
        Assert.AreEqual(39920, b[0].MZone[0].Code);
    }

    [Test]
    public static void WandNeedsConditionThenSearchesAndRecruitsAnotherName()
    {
        const string field = "m(39921) d(79895) d(39920) d(39921)";
        Play(field, Array.Empty<Func<OcgPrompt,OcgReply>>(),
            final:p => Assert.IsFalse(p.Activatable.Exists(a => a.Card.Code == 39921)));
        var b = Play(field + " g(39757,1)", new[] { Activate(39921) }, trigger:39921)[0];
        Assert.AreEqual(79895, b.Hand.Single().Code);
        Assert.AreEqual(39921, b.Grave.Single().Code);
        Assert.AreEqual(39921, b.Deck.Single().Code);
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 39920));
    }

    [Test]
    public static void AnotherOrcEffectAlsoUnlocksWandWithoutAFemale()
    {
        var b = Play("m(39920) m(39921,1) d(79896)", new[] { Activate(39920), Activate(39921) },
            pick:39920)[0];
        Assert.AreEqual(79896, b.Hand.Single().Code);
        CollectionAssert.AreEquivalent(new uint[] { 39920, 39921 }, b.Grave.Select(c => c.Code));
    }

    [Test]
    public static void ChopperRecruitHasNoPerNameLimit()
    {
        // Dark Hole destroys both copies in the same event. Each must recruit a different named Orc.
        var b = Play("m(39922) m(39922,1) h(53129443) d(39920) d(39921)",
            new[] { Activate(53129443) }, trigger:39922)[0];
        CollectionAssert.AreEquivalent(new uint[] { 39920, 39921 }, b.MZone.Where(c => c != null).Select(c => c.Code));
        Assert.AreEqual(2, b.Grave.Count(c => c.Code == 39922));
    }

    [Test]
    public static void OrcAttackRestrictionAndFemaleBattleTriggers()
    {
        Play("m(39920) m(39921,1) m(39922,2)", new Func<OcgPrompt,OcgReply>[] { Battle },
            final:p => Assert.IsEmpty(p.Attackers));
        foreach (int id in new[] { 39920, 39921, 39922 })
        {
            var b = Play($"m({id}) m(39757,0,1)", new Func<OcgPrompt,OcgReply>[] { Battle, Attack },
                trigger:id == 39922 ? 39922u : 0, notices:new[] { $"duel:{id}:battle" });
            Assert.AreEqual(39757, b[1].Grave.Single().Code);
            int attack = id == 39920 ? 2000 : id == 39921 ? 2200 : 2400;
            Assert.AreEqual(8000 - (id == 39922 ? 2 * attack : attack) + 1000, b[1].LP, id.ToString());
            Assert.AreEqual(attack, b[0].MZone[0].Attack, "Doubling ends after damage calculation");
        }
    }

    [Test]
    public static void ChopperCalculatesDamageInMainPhase()
    {
        var b = Play("m(39922) m(39921,0,1)", new[] { Activate(39922) },
            final:p => Assert.AreEqual(OcgPromptKind.IdleCommand, p.Kind));
        Assert.AreEqual(39921, b[1].Grave.Single().Code);
        Assert.AreEqual(7800, b[1].LP);
    }

    [Test]
    public static void WarbossRevealsRevivesAndEnablesSynchro()
    {
        var b = Play("m(39921) boss() g(39757,1)", new[] { Activate(39923) },
            notices:new[] { "duel:39923:revive" },
            verify:@"local tc=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_MZONE,0,nil,39757)
assert(tc and tc:GetFlagEffect(ERA_FLAG_NAKED)>0 and tc:IsHasEffect(EFFECT_ERA_TOUCH))",
            final:p => Assert.IsTrue(p.SpSummonable.Exists(c => c.Code == 39923)));
        Assert.AreEqual(39923, b[0].Extra.Single().Code);
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 39757 && c.Owner == 1));
        Assert.IsEmpty(b[1].Grave);
    }

    [Test]
    public static void WarbossEquipsFemaleAndBuffsAllOrcs()
    {
        var b = Play("m(39923) m(39920,1) m(39757,0,1)", new[] { Activate(39923) },
            notices:new[] { "duel:39923:equip" },
            verify:@"assert(not Era.IsAroused(Duel.GetFieldCard(0,LOCATION_MZONE,0)))");
        Assert.AreEqual(3500, b[0].MZone[0].Attack);
        Assert.AreEqual(2300, b[0].MZone[1].Attack);
        Assert.IsTrue(b[0].SZone.Any(c => c?.Code == 39757 && c.HasEquipTarget));
        Assert.IsEmpty(b[1].Grave);
    }

    [Test]
    public static void WarbossCanSpendTheEquipToSurvive()
    {
        var b = Play("m(39923) m(39920,1) m(39757,0,1)", new[] { Activate(39923), Activate(39920) },
            pick:39923, notices:new[] { "duel:39923:equip" });
        Assert.AreEqual(3200, b[0].MZone[0].Attack);
        Assert.AreEqual(39757, b[1].Grave.Single().Code);
        Assert.IsFalse(b[0].SZone.Any(c => c != null));
    }

    [Test]
    public static void EquippedWarbossCanAttackTheSecondFemale()
    {
        var b = Play("m(39923) m(39757,0,1) m(39757,1,1)",
            new Func<OcgPrompt,OcgReply>[] { Activate(39923), Battle, Attack },
            notices:new[] { "duel:39923:equip", "duel:39923:battle" });
        Assert.AreEqual(5200, b[1].LP, "Both the equipped monster and the battle target grant 300 ATK");
        Assert.AreEqual(3500, b[0].MZone[0].Attack);
    }

    [Test]
    public static void CarnivalAddsTwoAndUsesCombinedAttack()
    {
        var b = Play("h(79895) d(39920) d(39921) m(39757) m(39923,0,1)", new[] { Activate(79895) },
            pick:39923, takeTwo:true);
        CollectionAssert.AreEquivalent(new uint[] { 39920, 39921 }, b[0].Hand.Select(c => c.Code));
        Assert.AreEqual(39923, b[1].Grave.Single().Code);
        Assert.AreEqual(39757, b[0].MZone[0].Code);
    }

    [Test]
    public static void CarnivalBanishesForNormalSummonOnlyOnOpponentsTurn()
    {
        const string field = "m(39921) g(79895) h(39922)";
        var own = Play(field + " m(39920,1)", new[] { Activate(39920) }, trigger:79895, pick:39921)[0];
        Assert.AreEqual(39922, own.Hand.Single().Code);
        Assert.IsTrue(own.Grave.Any(c => c.Code == 79895));

        var opp = Play(field + " m(39920,0,1)", new Func<OcgPrompt,OcgReply>[] { p => p.EndPhase(), Activate(39920) },
            trigger:79895, pick:39921)[0];
        Assert.AreEqual(79895, opp.Removed.Single().Code);
        Assert.IsTrue(opp.MZone.Any(c => c?.Code == 39922));
        Assert.IsEmpty(opp.Hand);
    }

    [Test]
    public static void BaseSearchesSummonsCapturesAndChecksEndPhase()
    {
        var b = Play("h(79896) d(39920) m(39757,0,1) d(39758,1)",
            new Func<OcgPrompt,OcgReply>[] { Activate(79896), Activate(79896), Activate(39920), p => p.EndPhase() },
            trigger:79896, pick:39757,
            notices:new[] { "duel:39920:destroy", "duel:79896:capture", "duel:79896:endPhase" },
            verify:@"local tc=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_SZONE,0,nil,39757)
assert(tc and Era.IsSeedbag(tc) and tc:GetFlagEffect(ERA_FLAG_NAKED)>0 and tc:IsHasEffect(EFFECT_ERA_TOUCH))");
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 39920));
        Assert.IsTrue(b[0].SZone.Any(c => c?.Code == 39757 && c.FaceUp && c.Owner == 1));
        Assert.AreEqual(39758, b[1].Deck.Single().Code, "No unimplemented deck capture from printed effect ④");
    }

    [Test]
    public static void BaseDoesNotSummonADuplicateFromHand()
    {
        foreach (string duplicate in new[] { "m(39921)", "g(39921)" })
            Play("h(79896) d(39921) m(39757,0,1) " + duplicate, new[] { Activate(79896) },
                final:p => Assert.IsFalse(p.Activatable.Exists(a => a.Card.Code == 79896), duplicate));
    }

    [Test]
    public static void RescueRequestFindsOrcMonstersButNotSpells()
    {
        var b = Play("h(79670) d(39920) d(79895) d(39757,1)", new[] { Activate(79670) });
        Assert.AreEqual(39920, b[0].Hand.Single().Code);
        Assert.AreEqual(79895, b[0].Deck.Single().Code);
        Assert.AreEqual(39757, b[1].Grave.Single().Code);
    }

    [Test]
    public static void OrcPresetPlayout()
    {
        WithCatalog(() =>
        {
            var deck = JObject.Parse(File.ReadAllText(Path.Combine(Mod, "Presets", "Decks", "ERAOCG", "EraOrc.json")));
            uint[] Read(string zone) => deck[zone].SelectMany(r => Enumerable.Repeat((uint)r["id"], (int)r["copies"])).ToArray();
            var main = Read("main");
            var extra = Read("extra");
            EraCatalogChecks.CheckPresetSize(main.Length, extra.Length, "EraOrc");
            CollectionAssert.IsSubsetOf(new uint[] { 39920, 39921, 39922, 79895, 79896 }, main);
            CollectionAssert.Contains(extra, 39923u);
            var ids = main.Concat(extra).Distinct().ToArray();
            foreach (uint id in ids) Assert.IsTrue(OcgDuelHost.Supports(id), id.ToString());
            using var host = new OcgDuelHost(39920, new[] { main, main.ToArray() }, new[] { extra, extra.ToArray() },
                0, true, true, genders:OcgDuelHost.GenderTable(ids, null));
            host.StageNotified += (key, seat, values) => EraEventChecks.AssertDuelNotifyMatchesComPolarity(key,
                values.Length > 0 ? values[0] : 0, values.Length > 4 ? values[4] : 0);
            host.Level[0] = host.Level[1] = OcgBotLevel.Simple;
            for (int step = 0; step < 2500 && !host.Finished; step++) host.Step();
            Assert.IsNull(host.Error, host.Error);
            Assert.IsTrue(host.Finished, "Orc mirror duel did not finish");
        });
    }
}
