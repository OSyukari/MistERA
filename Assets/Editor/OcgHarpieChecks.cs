using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public static class OcgHarpieChecks
{
    static readonly string Root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
    static readonly string EraMod = Path.Combine(Root, "Mods", "OcgScriptsEra");
    static readonly string OcgMod = Path.Combine(Root, "Mods", "OcgScripts");

    static void WithCatalog(Action check)
    {
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "eraocg_archetypes.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(EraMod, "Cards", "ERAOCG_nsfw", "EraHarpie.json")));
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
EraGenderTable={
  [39730]=2,[39731]=1,[39732]=2,[39733]=1,[39734]=1,[39735]=1,[59732]=1,[59733]=1,
  [76812113]=1,[75064463]=1,[34100324]=1,[52040216]=2,[90238142]=1
}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function m(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_MZONE,seq or 0,pos or POS_FACEUP_ATTACK,true) end
local function s(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,seq or 0,pos or POS_FACEUP,true) end
local function g(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_GRAVE,0,POS_FACEUP,true) end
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

    static OcgReply Battle(OcgPrompt p) => p.BattlePhase();
    static OcgReply End(OcgPrompt p) => p.EndPhase();
    static OcgReply Attack(OcgPrompt p)
    {
        Assert.GreaterOrEqual(p.Attackers.Count, 1);
        return p.Attack(0);
    }

    static OcgPlayerBoard[] Play(string setup, Func<OcgPrompt, OcgReply>[] commands,
        uint trigger = 0, uint skipDesc = 0, uint pick = 0, string[] notices = null, string verify = null,
        Action<OcgPrompt> final = null, bool yesNo = true)
    {
        const string name = "harpie_scenario.lua";
        var board = new OcgBoard();
        var received = new List<string>();
        bool AcceptChain(OcgActivation a) => a.Card.Code == trigger && (skipDesc == 0 || a.Description != skipDesc);
        WithCatalog(() =>
        {
            OcgLibrary.SetVirtualScript(name, Setup + setup + "\nDebug.ReloadFieldEnd()");
            try
            {
                using var duel = OcgDuel.Create(39730);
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
                                    CollectionAssert.AreEqual(notices ?? Array.Empty<string>(), received, setup);
                                    return;
                                }
                                duel.Respond(commands[command++](p));
                            }
                            else if (p.Kind == OcgPromptKind.SelectChain && trigger != 0 &&
                                     p.Activatable.Exists(AcceptChain))
                                duel.Respond(p.Chain(p.Activatable.FindIndex(AcceptChain)));
                            else if (p.Kind == OcgPromptKind.SelectChain)
                                duel.Respond(p.Cancel());
                            else if (p.Kind == OcgPromptKind.EffectYesNo)
                                duel.Respond(yesNo ? p.Yes() : p.No());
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
    public static void MasterDragonBreedsServesAndReplacesDestruction()
    {
        // ① Trigger when female Harpie activates effect -> +500 ATK + SS 39731 + breed notify; ② revives discarded 39734 + serve notify
        var b = Play("m(39730) m(39733,1) h(39734) d(79730) d(39731)",
            new[] { Activate(39734), Activate(39730) },
            trigger: 39730, pick: 39733,
            notices: new[] { "duel:39730:breed", "duel:39730:serve" });
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 39733 && c.Attack == 2300));
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 39731));
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 39734));

        // ③ Destruction replacement sends female Harpie to GY instead of destroying 39730 in battle
        var r = Play("m(39730) m(39733,1) m(39730,0,1)",
            new Func<OcgPrompt, OcgReply>[] { Battle, p => p.Attack(p.Attackers.FindIndex(a => a.Card.Code == 39730)) },
            yesNo: true);
        Assert.IsTrue(r[0].MZone.Any(c => c?.Code == 39730));
        Assert.IsTrue(r[0].Grave.Any(c => c.Code == 39733));
        Assert.IsTrue(r[1].Grave.Any(c => c.Code == 39730));
    }

    [Test]
    public static void BabyHarpieTributesForLevel2PlusFemale()
    {
        var b = Play("m(39731) d(39733) d(39731)", new[] { Activate(39731) }, pick: 39733)[0];
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 39733));
        Assert.IsTrue(b.Grave.Any(c => c.Code == 39731));
    }

    [Test]
    public static void ChildDragonEvolvesProtectsAndGainsAtk()
    {
        // Blocked when higher-level male Harpie (39730 Lv7) is on field
        Play("m(39732) m(39730,1) d(39730)", Array.Empty<Func<OcgPrompt, OcgReply>>(),
            final: p => Assert.IsFalse(p.Activatable.Exists(a => a.Card.Code == 39732)));

        // Allowed when only female Harpie is on field (+200 ATK from ② before tributing)
        var b = Play("m(39732) m(39733,1) d(39730)",
            new[] { Activate(39732) })[0];
        Assert.IsTrue(b.MZone.Any(c => c?.Code == 39730));
        Assert.IsTrue(b.Grave.Any(c => c.Code == 39732));
    }

    [Test]
    public static void PetHarpieRuleNameSummonsMasterAndBuffsOnBattle()
    {
        // ① Summons 39730 when no male Harpie is on field; rule name is Harpie Lady (76812113)
        var b = Play("m(39733) d(39730) m(39731,0,1)",
            new Func<OcgPrompt, OcgReply>[] { Activate(39733), Battle, Attack },
            trigger: 39733,
            verify: @"local tc=Duel.GetFieldCard(0,LOCATION_MZONE,0)
assert(tc and tc:IsCode(76812113) and tc:IsCode(39733))");
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 39730 && c.Attack == 3000));
    }

    [Test]
    public static void PetHarpieQueenRuleNameSearchesNestAndGrantsPiercing()
    {
        var b = Play("h(39734) d(79730) m(39734) m(39730,1) m(39731,0,1,POS_FACEUP_DEFENSE)",
            new Func<OcgPrompt, OcgReply>[] { Activate(39734), Battle, p => p.Attack(p.Attackers.FindIndex(a => a.Card.Code == 39730)) },
            verify: @"local tc=Duel.GetFieldCard(0,LOCATION_MZONE,0)
assert(tc and tc:IsCode(75064463) and tc:IsCode(39734))");
        Assert.IsTrue(b[0].Hand.Any(c => c.Code == 79730));
        Assert.AreEqual(6000, b[1].LP, "Master Dragon (2500) pierces 500 DEF for 2000 damage");
    }

    [Test]
    public static void PetHarpieGirlRuleNameRevivesBuffsAndReacts()
    {
        var b = Play("m(39730) g(39735) g(39733) d(79730) d(79730,1)",
            new Func<OcgPrompt, OcgReply>[] { Activate(39735), End },
            notices: new[] { "duel:39735:reaction" },
            verify: @"local tc=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_MZONE,0,nil,39735)
assert(tc and tc:IsCode(34100324))");
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 39735));
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 39730 && c.Attack == 2700), "+200 ATK from 2 female Harpies (field + GY)");
    }

    [Test]
    public static void HybridDragonHarpieGyFusionSpinBattleBurnAndEndPhaseRecruit()
    {
        // GY Contact Fusion -> Quick Effect spin -> Battle male monster -> destroy + burn + counter -> End Phase recruit
        var b = Play("ex(59732) g(39733) g(39730) g(39734) s(87639778,0,1,POS_FACEDOWN) m(39732,0,1) d(39731) d(39731,1)",
            new Func<OcgPrompt, OcgReply>[] { Activate(59732), Activate(59732), Battle, Attack, End },
            trigger: 59732, skipDesc: 59732 * 16 + 1, pick: 39734);
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 59732));
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 39731 || c?.Code == 39734), "End Phase removes counter and recruits Lv4- Harpie");
        Assert.IsFalse(b[1].SZone.Any(c => c != null), "Opponent S/T returned to Deck");
        Assert.AreEqual(4200, b[1].LP, "Destroyed 1500 ATK male monster (1500 burn) then replay direct attack (2300)");
    }

    [Test]
    public static void SlaveHarpieLinkDestroysProtectsAndDebuffsAfterBattle()
    {
        // ① Target 1 female Harpie + 2 opponent cards and destroy all 3
        var b = Play("m(59733) m(39733,1) m(39731,0,1) s(79730,0,1)",
            new[] { Activate(59733) }, pick: 39733);
        Assert.IsTrue(b[0].Grave.Any(c => c.Code == 39733));
        Assert.IsTrue(b[1].Grave.Any(c => c.Code == 39731));
        Assert.IsTrue(b[1].Grave.Any(c => c.Code == 79730));

        // ② Battle indestructible with male Harpie + ③ debuff opponent -500 and buff female Harpies +200
        var c = Play("m(59733) m(39730,1) m(39730,0,1)",
            new Func<OcgPrompt, OcgReply>[] { Battle, Attack },
            trigger: 59733);
        Assert.IsTrue(c[0].MZone.Any(c0 => c0?.Code == 59733 && c0.Attack == 2200));
        Assert.IsTrue(c[1].MZone.Any(c1 => c1?.Code == 39730 && c1.Attack == 2000));
    }

    [Test]
    public static void LoveNestSearchesProtectsBuffsAndBreedsInEndPhase()
    {
        var b = Play("h(79730) m(39730) m(39733,1) d(39734) d(39731) d(39731,1)",
            new Func<OcgPrompt, OcgReply>[] { Activate(79730), Activate(79730), End },
            pick: 39734,
            notices: new[] { "duel:79730:nest" });
        Assert.IsTrue(b[0].Hand.Any(c => c.Code == 39734));
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 39730 && c.Attack == 2700));
    }

    [Test]
    public static void HarpiePresetPlayout()
    {
        WithCatalog(() =>
        {
            var deck = JObject.Parse(File.ReadAllText(Path.Combine(EraMod, "Presets", "Decks", "ERAOCG", "EraHarpie.json")));
            uint[] Read(string zone) => deck[zone].SelectMany(r => Enumerable.Repeat((uint)r["id"], (int)r["copies"])).ToArray();
            var main = Read("main");
            var extra = Read("extra");
            EraCatalogChecks.CheckPresetSize(main.Length, extra.Length, "EraHarpie");
            CollectionAssert.IsSubsetOf(new uint[] { 39730, 39731, 39732, 39733, 39734, 39735, 79730 }, main);
            CollectionAssert.IsSubsetOf(new uint[] { 59732, 59733 }, extra);
            var ids = main.Concat(extra).Distinct().ToArray();
            foreach (uint id in ids) Assert.IsTrue(OcgDuelHost.Supports(id), id.ToString());
            using var host = new OcgDuelHost(39730, new[] { main, main.ToArray() }, new[] { extra, extra.ToArray() },
                0, true, true, genders: OcgDuelHost.GenderTable(ids, null));
            host.StageNotified += (key, seat, values) => EraEventChecks.AssertDuelNotifyMatchesComPolarity(key,
                values.Length > 0 ? values[0] : 0, values.Length > 4 ? values[4] : 0);
            host.Level[0] = host.Level[1] = OcgBotLevel.Simple;
            for (int step = 0; step < 2500 && !host.Finished; step++) host.Step();
            Assert.IsNull(host.Error, host.Error);
            Assert.IsTrue(host.Finished, "EraHarpie mirror duel did not finish");
        });
    }
}
