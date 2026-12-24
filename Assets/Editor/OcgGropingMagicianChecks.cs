using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public static class OcgGropingMagicianChecks
{
    static readonly string Root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
    static readonly string Mod = Path.Combine(Root, "Mods", "OcgScriptsEra");

    static void WithCatalog(Action check)
    {
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        foreach (string module in new[] { "EraGropingMagician", "EraSlime" })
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

    // 39757 = Female (ATK 1000 / DEF 1000), 39920 = Male placeholder (use 53129443 Dark Hole for destruction)
    const string Setup = @"
EraGenderTable={[39757]=1,[14558127]=1,[59438930]=1,[97268402]=1,[29301450]=1,[65741786]=1,[2857636]=2}
EraDuelistCode={[0]=100001,[1]=100002}
EraGenderTable[100001]=2
EraGenderTable[100002]=1
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function m(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_MZONE,seq or 0,pos or POS_FACEUP_ATTACK,true) end
local function s(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,seq or 0,pos or POS_FACEDOWN,true) end
local function g(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_GRAVE,0,POS_FACEUP,true) end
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
        const string name = "groping_magician_scenario.lua";
        var board = new OcgBoard();
        var received = new List<string>();
        WithCatalog(() =>
        {
            OcgLibrary.SetVirtualScript(name, Setup + setup + "\nDebug.ReloadFieldEnd()");
            try
            {
                using var duel = OcgDuel.Create(39690);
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
                                int srcCode = values.Count > 0 ? values[0] : 0;
                                int tgtCode = values.Count > 4 ? values[4] : 0;
                                EraEventChecks.AssertDuelNotifyMatchesComPolarity(key, srcCode, tgtCode);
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
                            else if (p.Kind == OcgPromptKind.SelectChain && command > 0 && trigger != 0 &&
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
                Assert.Fail("No final prompt for " + setup + " after " + command + " commands");
            }
            finally { OcgLibrary.RemoveVirtualScript(name); }
        });
        return board.Players;
    }

    [Test]
    public static void MomiMomiHandGropeBattleIndestructibleAndDirectAttack()
    {
        var b = Play("m(39690) m(39757,0,1)", new Func<OcgPrompt, OcgReply>[] { Activate(39690), Battle, Attack },
            notices: new[] { "duel:39690:grope", "duel:39690:battle" },
            verify: @"local tc=Duel.GetFieldCard(1,LOCATION_MZONE,0)
assert(tc and tc:GetAttack()==500 and tc:GetDefense()==500 and tc:IsHasEffect(EFFECT_CANNOT_ATTACK))");
        Assert.AreEqual(39690, b[0].MZone[0].Code, "Battle indestructible");
        Assert.AreEqual(39757, b[1].MZone[0].Code, "Opponent monster also battle indestructible");

        Play("m(39690)", new Func<OcgPrompt, OcgReply>[] { Battle, Attack },
            notices: new[] { "duel:39690:battle_direct" });
    }

    [Test]
    public static void MomiMomiHandEquipsOnTributeAndNegatesAttack()
    {
        var b = Play("m(39690) g(79660) m(39757,0,1)",
            new Func<OcgPrompt, OcgReply>[] { Activate(79660), End, Battle, Attack },
            trigger: 39690,
            notices: new[] { "duel:39690:equip", "duel:39690:reaction", "duel:39690:reaction", "duel:39690:attack_stop" });
        Assert.AreEqual(79660, b[0].Hand.Single().Code);
        Assert.IsTrue(b[0].SZone.Any(c => c?.Code == 39690 && c.HasEquipTarget));
        Assert.AreEqual(8000, b[0].LP, "Equipped Momi-Momi Hand negated the attack");
    }

    [Test]
    public static void ZupoZupoFingerLocksMaterialsOnFieldAndWhileEquipped()
    {
        var b = Play("m(39691) g(79660) m(39757,0,1)",
            new Func<OcgPrompt, OcgReply>[] { Activate(39691), Activate(79660) },
            trigger: 39691,
            notices: new[] { "duel:39691:grope", "duel:39691:equip" },
            verify: @"local tc=Duel.GetFieldCard(1,LOCATION_MZONE,0)
assert(tc and tc:GetAttack()==500 and tc:IsHasEffect(EFFECT_CANNOT_BE_LINK_MATERIAL) and tc:IsHasEffect(EFFECT_CANNOT_BE_XYZ_MATERIAL))");
        Assert.IsTrue(b[0].SZone.Any(c => c?.Code == 39691 && c.HasEquipTarget));
    }

    [Test]
    public static void BuchuBuchuLipTargetsGenderedAndSilencesEffects()
    {
        var b = Play("m(39692) g(79660) m(2857636,0,1)",
            new Func<OcgPrompt, OcgReply>[] { Activate(39692), Activate(79660) },
            trigger: 39692,
            notices: new[] { "duel:39692:grope", "duel:39692:equip" },
            verify: @"local tc=Duel.GetFieldCard(1,LOCATION_MZONE,0)
assert(tc and tc:GetAttack()==1400 and tc:IsHasEffect(EFFECT_CANNOT_TRIGGER))");
        Assert.IsTrue(b[0].SZone.Any(c => c?.Code == 39692 && c.HasEquipTarget));
    }

    [Test]
    public static void GuniGuniFingerSwitchesToDefenseAndStopsEquippedAttack()
    {
        var b = Play("m(39693) g(79660) m(39757,0,1)",
            new Func<OcgPrompt, OcgReply>[] { Activate(39693), Activate(79660) },
            trigger: 39693,
            notices: new[] { "duel:39693:grope", "duel:39693:equip" },
            verify: @"local tc=Duel.GetFieldCard(1,LOCATION_MZONE,0)
assert(tc and tc:GetAttack()==500 and tc:IsDefensePos() and tc:IsHasEffect(EFFECT_CANNOT_CHANGE_POSITION))");
        Assert.IsTrue(b[0].SZone.Any(c => c?.Code == 39693 && c.HasEquipTarget));

        var b2 = Play("m(39693) g(79660) m(39757,0,1)",
            new Func<OcgPrompt, OcgReply>[] { Activate(79660), End, Battle, Attack },
            trigger: 39693,
            notices: new[] { "duel:39693:equip", "duel:39693:reaction", "duel:39693:reaction", "duel:39693:attack_stop" },
            verify: @"local tc=Duel.GetFieldCard(1,LOCATION_MZONE,0)
assert(tc and tc:IsDefensePos())");
        Assert.AreEqual(8000, b2[0].LP, "Switching to Defense Position stopped the attack");
    }

    [Test]
    public static void SummoningRitualAndThreeSetWorkCorrectly()
    {
        var b = Play("h(79660) d(39690)", new[] { Activate(79660) });
        Assert.AreEqual(7500, b[0].LP);
        Assert.AreEqual(39690, b[0].MZone[0].Code);

        var b2 = Play("h(79661) g(39690) g(39691) g(39692)", new[] { Activate(79661) });
        Assert.AreEqual(1, b2[0].MZone.Count(c => c != null));
        Assert.AreEqual(1, b2[0].Hand.Count);
        Assert.AreEqual(1, b2[0].Deck.Count);
        Assert.AreEqual(79661, b2[0].Grave.Single().Code);
    }

    [Test]
    public static void CircleSummonsRedirectsAndRevivesFromSZone()
    {
        var b = Play("s(99660,0,0) d(39690,0) m(39757,0,1) d(14558127,1)",
            new Func<OcgPrompt, OcgReply>[] { End, Battle, Attack },
            trigger: 99660,
            verify: @"local oc=Duel.GetFirstMatchingCard(Card.IsCode,1,LOCATION_MZONE,0,nil,14558127)
assert(oc and oc:IsDefensePos() and oc:IsDisabled())");
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 39690), "Summoned Unconfirmed <= 1000 ATK from Deck");
        Assert.AreEqual(7500, b[0].LP, "Redirected 1000 ATK attack into 500 ATK Momi-Momi Hand");

        var b2 = Play("m(39690) g(79660) g(99660) m(39757,0,1)",
            new Func<OcgPrompt, OcgReply>[] { Activate(79660), Activate(99660) },
            trigger: 39690);
        Assert.AreEqual(99660, b2[0].Removed.Single().Code);
        Assert.IsTrue(b2[0].MZone.Any(c => c?.Code == 39690));
        Assert.IsFalse(b2[0].SZone.Any(c => c?.Code == 39690));
    }

    [Test]
    public static void GropingMagicianPresetPlayout()
    {
        WithCatalog(() =>
        {
            var deck = JObject.Parse(File.ReadAllText(Path.Combine(Mod, "Presets", "Decks", "ERAOCG", "EraGropingMagician.json")));
            uint[] Read(string zone) => deck[zone].SelectMany(r => Enumerable.Repeat((uint)r["id"], (int)r["copies"])).ToArray();
            var main = Read("main");
            var extra = Read("extra");
            EraCatalogChecks.CheckPresetSize(main.Length, extra.Length, "EraGropingMagician");
            CollectionAssert.IsSubsetOf(new uint[] { 39690, 39691, 39692, 39693, 79660, 79661, 99660 }, main);
            var ids = main.Concat(extra).Distinct().ToArray();
            foreach (uint id in ids) Assert.IsTrue(OcgDuelHost.Supports(id), id.ToString());
            using var host = new OcgDuelHost(39690, new[] { main, main.ToArray() }, new[] { extra, extra.ToArray() },
                0, true, true, genders: OcgDuelHost.GenderTable(ids, null));
            host.StageNotified += (key, seat, values) => EraEventChecks.AssertDuelNotifyMatchesComPolarity(key,
                values.Length > 0 ? values[0] : 0, values.Length > 4 ? values[4] : 0);
            host.Level[0] = host.Level[1] = OcgBotLevel.Simple;
            for (int step = 0; step < 2500 && !host.Finished; step++) host.Step();
            Assert.IsNull(host.Error, host.Error);
            Assert.IsTrue(host.Finished, "GropingMagician mirror duel did not finish");
        });
    }
}
