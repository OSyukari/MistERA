using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public static class OcgPossessionChecks
{
    static readonly string Root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
    static readonly string Mod = Path.Combine(Root, "Mods", "OcgScriptsEra");

    static void WithCatalog(Action check)
    {
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        foreach (string module in new[] { "EraPossession", "EraGeneric", "EraSlime" })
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
EraGenderTable={[39757]=1,[39758]=1,[39660]=1,[39670]=1,[39920]=2}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function m(id,seq,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_MZONE,seq or 0,POS_FACEUP_ATTACK,true) end
local function f(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,5,POS_FACEUP,true) end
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
        uint trigger = 0, int option = -1, uint pick = 0, string[] notices = null,
        string verify = null, Action<OcgPrompt> final = null)
    {
        const string name = "possession_scenario.lua";
        var board = new OcgBoard();
        var received = new List<string>();
        WithCatalog(() =>
        {
            OcgLibrary.SetVirtualScript(name, Setup + setup + "\nDebug.ReloadFieldEnd()");
            try
            {
                using var duel = OcgDuel.Create(79790);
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
                            else if (p.Kind == OcgPromptKind.SelectChain && command > 0 && trigger != 0 &&
                                     p.Activatable.Exists(a => a.Card.Code == trigger))
                                duel.Respond(p.Chain(p.Activatable.FindIndex(a => a.Card.Code == trigger)));
                            else if (p.Kind == OcgPromptKind.Option && option >= 0 && option < p.Values.Count)
                                duel.Respond(p.Choose(option));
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
    public static void HuntingGroundNegatesBurnsAndHealsOnOpponentAttack()
    {
        var b = Play("f(79790,0) h(99790,0) m(39757,0,1) d(99791,0) d(99791,1)",
            new Func<OcgPrompt, OcgReply>[] { End, Battle, Attack },
            trigger: 79790, option: 0);
        Assert.AreEqual(8500, b[0].LP, "Heals half of 1000 ATK (500 LP)");
        Assert.AreEqual(7500, b[1].LP, "Inflicts half of 1000 ATK (500 damage)");
        Assert.AreEqual(99790, b[0].Grave.Single().Code);
    }

    [Test]
    public static void HuntingGroundCanSearchPossessionTrapInsteadOfNegating()
    {
        var b = Play("f(79790,0) h(99790,0) m(39757,0,1) d(99791,0) d(99791,1)",
            new Func<OcgPrompt, OcgReply>[] { End, Battle, Attack },
            trigger: 79790, option: 1, pick: 99791);
        Assert.AreEqual(7000, b[0].LP, "Attack goes through when choosing search option");
        Assert.IsTrue(b[0].Hand.Any(c => c.Code == 99791));
        Assert.AreEqual(99790, b[0].Grave.Single().Code);
    }

    [Test]
    public static void PossessionReturnProtectsAndRecyclesThreeToDrawOne()
    {
        var b = Play("s(79791,0,0,POS_FACEUP) f(79790,0) g(99790,0) g(99791,0) g(99792,0) d(79790,0)",
            new[] { Activate(79791) },
            verify: @"local fg=Duel.GetFieldCard(0,LOCATION_FZONE,0)
assert(fg and fg:IsHasEffect(EFFECT_INDESTRUCTABLE_EFFECT))
local sr=Duel.GetFieldCard(0,LOCATION_SZONE,0)
assert(sr and not sr:IsHasEffect(EFFECT_INDESTRUCTABLE_EFFECT))")[0];
        Assert.AreEqual(1, b.Hand.Count);
        Assert.IsEmpty(b.Grave);
        Assert.AreEqual(3, b.Deck.Count);
    }

    [Test]
    public static void ResonatingGhostActivatesFromHandStealsSearchesAndKissesOnAttack()
    {
        // Without Hunting Ground, cannot activate from hand
        Play("h(99790,0) m(39757,0,1)", Array.Empty<Func<OcgPrompt, OcgReply>>(),
            final: p => Assert.IsFalse(p.Activatable.Exists(a => a.Card.Code == 99790)));

        // With Hunting Ground, activates from hand, takes control of 39757 (buffed to 2200 ATK), attacks 39758 (1000 ATK, fires kiss), then searches in End Phase
        var b = Play("f(79790,0) h(99790,0) local a=m(39757,0,1) local e=Effect.CreateEffect(a) e:SetType(EFFECT_TYPE_SINGLE) e:SetCode(EFFECT_SET_BASE_ATTACK) e:SetValue(2200) a:RegisterEffect(e) m(39758,1,1) d(79791,0) d(79791,1)",
            new Func<OcgPrompt, OcgReply>[] { Activate(99790), Battle, Attack, End },
            trigger: 99790, pick: 39757,
            notices: new[] { "duel:99790:attack" });
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 39757));
        Assert.IsTrue(b[0].Hand.Any(c => c.Code == 79791));
    }

    [Test]
    public static void MimickingGhostGrantsDirectAttackAndFiresCaressOnFemaleTarget()
    {
        // Activate 99791 from hand, attack 39670 to fire caress, then verify ② grants EFFECT_DIRECT_ATTACK
        var b = Play("f(79790,0) h(99791,0) m(39660,0,1) m(39670,1,1)",
            new Func<OcgPrompt, OcgReply>[] { Activate(99791), Battle, Attack },
            pick: 39660,
            notices: new[] { "duel:99791:attack" });
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 39660));

        // Direct attack with ② active bypasses opponent's monster
        var direct = Play("f(79790,0) h(99791,0) m(39660,0,1) m(39670,1,1)",
            new Func<OcgPrompt, OcgReply>[] { Activate(99791), Activate(99791) },
            pick: 39660,
            verify: @"local tc=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_MZONE,0,nil,39660)
assert(tc and tc:IsHasEffect(EFFECT_DIRECT_ATTACK))");
        Assert.IsTrue(direct[0].MZone.Any(c => c?.Code == 39660));
    }

    [Test]
    public static void CorruptingGhostBuildsThreeCountersAndUnlocksAtThree()
    {
        // Activate 99792 from hand, pass 3 End Phases -> counters 1, 2, 3 -> +1500 ATK (3700) & can attack!
        var b = Play("f(79790,0) h(99792,0) m(39660,0,1) m(39670,1,1) d(79790,0) d(79790,0) d(79790,0) d(79790,1) d(79790,1) d(79790,1)",
            new Func<OcgPrompt, OcgReply>[] { Activate(99792), End, End, End, End, Battle, Attack },
            pick: 39660,
            notices: new[] { "duel:99792:endPhase_1", "duel:99792:endPhase_2", "duel:99792:endPhase_3", "duel:99792:attack" },
            verify: @"local eq=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_SZONE,0,nil,99792)
assert(eq and eq:GetCounter(0x1e09)==3)");
        var stolen = b[0].MZone.FirstOrDefault(c => c?.Code == 39660);
        Assert.IsNotNull(stolen);
        Assert.AreEqual(3700, stolen.Attack, "2200 base + 3*500 Pollution Counters");
    }

    [Test]
    public static void PossessionPresetPlayout()
    {
        WithCatalog(() =>
        {
            var deck = JObject.Parse(File.ReadAllText(Path.Combine(Mod, "Presets", "Decks", "ERAOCG", "EraPossession.json")));
            uint[] Read(string zone) => deck[zone].SelectMany(r => Enumerable.Repeat((uint)r["id"], (int)r["copies"])).ToArray();
            var main = Read("main");
            var extra = Read("extra");
            EraCatalogChecks.CheckPresetSize(main.Length, extra.Length, "EraPossession");
            CollectionAssert.IsSubsetOf(new uint[] { 79790, 79791, 99790, 99791, 99792 }, main);
            var ids = main.Concat(extra).Distinct().ToArray();
            foreach (uint id in ids) Assert.IsTrue(OcgDuelHost.Supports(id), id.ToString());
            using var host = new OcgDuelHost(79790, new[] { main, main.ToArray() }, new[] { extra, extra.ToArray() },
                0, true, true, genders: OcgDuelHost.GenderTable(ids, null));
            host.StageNotified += (key, seat, values) => EraEventChecks.AssertDuelNotifyMatchesComPolarity(key,
                values.Length > 0 ? values[0] : 0, values.Length > 4 ? values[4] : 0);
            host.Level[0] = host.Level[1] = OcgBotLevel.Simple;
            for (int step = 0; step < 2500 && !host.Finished; step++) host.Step();
            Assert.IsNull(host.Error, host.Error);
            Assert.IsTrue(host.Finished, "Possession mirror duel did not finish");
        });
    }
}
