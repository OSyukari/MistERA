using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public static class OcgSecretBeeChecks
{
    static readonly string Root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
    static readonly string Mod = Path.Combine(Root, "Mods", "OcgScriptsEra");

    static void WithCatalog(Action check)
    {
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        foreach (string module in new[] { "EraSecretBee", "EraSlime" })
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
EraGenderTable={[39721]=2,[39722]=2,[39723]=2,[39724]=2,[39725]=2,[59720]=1,[39757]=1}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function m(id,seq,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_MZONE,seq or 0,POS_FACEUP_ATTACK,true) end
local function p(id,seq) return Debug.AddCard(id,0,0,LOCATION_PZONE,seq or 0,POS_FACEUP,true) end
local function g(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_GRAVE,0,POS_FACEUP,true) end
local function d(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_DECK,0,POS_FACEDOWN) end
local function h(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_HAND,0,POS_FACEUP) end
local function ex(id,faceup) return Debug.AddCard(id,0,0,LOCATION_EXTRA,0,faceup and POS_FACEUP or POS_FACEDOWN,faceup or false) end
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
        Assert.AreEqual(1, p.Attackers.Count);
        return p.Attack(0);
    }

    static OcgPlayerBoard[] Play(string setup, Func<OcgPrompt, OcgReply>[] commands,
        uint trigger = 0, uint pick = 0, string[] notices = null, string verify = null,
        Action<OcgPrompt> final = null)
    {
        const string name = "secretbee_scenario.lua";
        var board = new OcgBoard();
        var received = new List<string>();
        WithCatalog(() =>
        {
            OcgLibrary.SetVirtualScript(name, Setup + setup + "\nDebug.ReloadFieldEnd()");
            try
            {
                using var duel = OcgDuel.Create(39721);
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
                                int recvCode = values.Count > 4 ? values[4] : 0;
                                EraEventChecks.AssertDuelNotifyMatchesComPolarity(key, values[0], recvCode);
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
                                     p.Activatable.Exists(a => a.Card.Code == trigger))
                                duel.Respond(p.Chain(p.Activatable.FindIndex(a => a.Card.Code == trigger)));
                            else if (p.Kind == OcgPromptKind.SelectCard && pick != 0 &&
                                     p.Cards.Exists(c => c.Card.Code == pick))
                                duel.Respond(p.Select(new[] { p.Cards.FindIndex(c => c.Card.Code == pick) }));
                            else if (p.Kind == OcgPromptKind.YesNo || p.Kind == OcgPromptKind.EffectYesNo)
                                duel.Respond(p.Yes());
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
    public static void Level1BeesAttackBurnAndNegateAttack()
    {
        foreach (int id in new[] { 39721, 39722, 39723, 39724 })
        {
            var b = Play($"m({id}) m(39757,0,1)", new Func<OcgPrompt, OcgReply>[] { Battle, Attack },
                notices: new[] { $"duel:{id}:attack_monster" });
            Assert.AreEqual(7600, b[1].LP, id.ToString());
            Assert.AreEqual(39757, b[1].MZone[0].Code, "Attack negated so target survives");
            Assert.AreEqual((uint)id, b[0].MZone[0].Code);
        }
    }

    [Test]
    public static void Level1BeePendulumSummonAndEndPhaseBurnHeal()
    {
        var b = Play("p(39721,0) h(39722) d(39723) d(39724,1)",
            new Func<OcgPrompt, OcgReply>[] { Activate(39721), p => p.EndPhase() },
            trigger: 39721,
            notices: new[] { "duel:39721:endPhase" });
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 39722));
        Assert.AreEqual(8400, b[0].LP);
        Assert.AreEqual(7600, b[1].LP);
    }

    [Test]
    public static void DanceDestroysFloatsFromDeckAndPlacesInPendulumZone()
    {
        var b = Play("m(39721) h(79755) d(39722) d(39723) d(39724)",
            new[] { Activate(79755) }, trigger: 39721, pick: 39722);
        Assert.IsTrue(b[0].Extra.Any(c => c.Code == 39721 && c.FaceUp));
        Assert.AreEqual(8400, b[0].LP);
        Assert.GreaterOrEqual(b[0].MZone.Count(c => c != null), 2);
        Assert.IsTrue(b[0].SZone.Any(c => c != null && c.FaceUp));
    }

    [Test]
    public static void FortressSearchesSecretHoneyAndRevivesVespoideaForQueenEquip()
    {
        var b = Play("h(79756) d(79755) g(39725) ex(59720,false) h(39757,1)",
            new[] { Activate(79756), Activate(79756) }, trigger: 39725,
            notices: new[] { "duel:39725:equip" });
        Assert.AreEqual(79755, b[0].Hand.Single().Code);
        Assert.AreEqual(79756, b[0].Removed.Single().Code);
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 39725));
        Assert.IsTrue(b[0].SZone.Any(c => c?.Code == 59720 && c.HasEquipTarget));
        Assert.AreEqual(39757, b[1].Grave.Single().Code);
        Assert.IsEmpty(b[1].Hand);
    }

    [Test]
    public static void EquippedQueenUterusBuffsLevel1BeesAndBurns()
    {
        var b = Play("m(39721) g(79756) g(39725) ex(59720,false) m(39757,0,1)",
            new Func<OcgPrompt, OcgReply>[] { Activate(79756), Battle, p => p.Attack(p.Attackers.FindIndex(a => a.Card.Code == 39721)) },
            trigger: 39725,
            notices: new[] { "duel:39725:equip", "duel:39721:attack_monster" });
        Assert.AreEqual(800, b[0].MZone[0].Attack, "Equipped Queen Uterus in S/T Zone boosts Lv1 Secret Bees by 400 ATK");
        Assert.AreEqual(7200, b[1].LP);
    }

    [Test]
    public static void QueenUterusAttacksMonsterNegatesAndBurns()
    {
        var b = Play("m(59720) m(39757,0,1)", new Func<OcgPrompt, OcgReply>[] { Battle, Attack },
            notices: new[] { "duel:59720:attack_monster" });
        Assert.AreEqual(4700, b[1].LP);
        Assert.AreEqual(39757, b[1].MZone[0].Code);
    }

    [Test]
    public static void SecretBeePresetPlayout()
    {
        WithCatalog(() =>
        {
            var deck = JObject.Parse(File.ReadAllText(Path.Combine(Mod, "Presets", "Decks", "ERAOCG", "EraSecretBee.json")));
            uint[] Read(string zone) => deck[zone].SelectMany(r => Enumerable.Repeat((uint)r["id"], (int)r["copies"])).ToArray();
            var main = Read("main");
            var extra = Read("extra");
            EraCatalogChecks.CheckPresetSize(main.Length, extra.Length, "EraSecretBee");
            CollectionAssert.IsSubsetOf(new uint[] { 39721, 39722, 39723, 39724, 39725, 79755, 79756 }, main);
            CollectionAssert.Contains(extra, 59720u);
            var ids = main.Concat(extra).Distinct().ToArray();
            foreach (uint id in ids) Assert.IsTrue(OcgDuelHost.Supports(id), id.ToString());
            using var host = new OcgDuelHost(39721, new[] { main, main.ToArray() }, new[] { extra, extra.ToArray() },
                0, true, true, genders: OcgDuelHost.GenderTable(ids, null));
            host.StageNotified += (key, seat, values) => EraEventChecks.AssertDuelNotifyMatchesComPolarity(key,
                values.Length > 0 ? values[0] : 0, values.Length > 4 ? values[4] : 0);
            host.Level[0] = host.Level[1] = OcgBotLevel.Simple;
            for (int step = 0; step < 2500 && !host.Finished; step++) host.Step();
            Assert.IsNull(host.Error, host.Error);
            Assert.IsTrue(host.Finished, "SecretBee mirror duel did not finish");
        });
    }
}
