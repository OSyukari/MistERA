using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public class OcgYouChecks
{
    static readonly string Root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
    static readonly string Mod = Path.Combine(Root, "Mods", "OcgScriptsEra");
    static readonly string OcgMod = Path.Combine(Root, "Mods", "OcgScripts");

    static void WithCatalog(Action check)
    {
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "Generic.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "OCGStaples.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "OCGSpells.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "Staples.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraGeneric.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraMindControl.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraClimaxMagic.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraAnusphere.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraYou.json")));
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
EraGenderTable={[9990]=2,[14558127]=1,[46986414]=2,[39547]=1,[139547]=1,[139548]=1,[139549]=1,[39870]=0,[39871]=0}
EraCardTable={[79880]=true,[79881]=true,[79882]=true,[79883]=true,[79884]=true,[39547]=true,[139547]=true,[139548]=true,[139549]=true,[39870]=true,[39871]=true,[39872]=true}
EraDuelistCode={[0]=9990,[1]=14558127}
EraDuelistTechnique={[0]=2,[1]=2}
EraDuelistShapeDamage={[0]=1000,[1]=0}
EraDuelistAttack={[0]=1500}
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

    static OcgReply EndPhase(OcgPrompt p) => p.EndPhase();

    static OcgPlayerBoard[] Play(string setup, Func<OcgPrompt, OcgReply>[] commands,
        uint trigger = 0, uint pick = 0, uint[] picks = null, string[] notices = null, string verify = null,
        bool yes = true, int optionIndex = 0)
    {
        const string name = "you_scenario.lua";
        var board = new OcgBoard();
        var received = new List<string>();
        WithCatalog(() =>
        {
            OcgLibrary.SetVirtualScript(name, Setup + setup + "\nDebug.ReloadFieldEnd()");
            try
            {
                using var duel = OcgDuel.Create(79880);
                Assert.IsTrue(duel.LoadScript(name), setup);
                duel.Start();
                var p = new OcgPrompt();
                var values = new List<int>();
                int command = 0;
                int pickIndex = 0;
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
                                else
                                {
                                    int ci = command > 0 && trigger != 0 ? p.Activatable.FindIndex(a => a.Card.Code == trigger) : -1;
                                    duel.Respond(ci >= 0 ? p.Chain(ci) : p.Pass());
                                }
                            }
                            else if (p.Kind == OcgPromptKind.SelectCard || p.Kind == OcgPromptKind.SelectTribute || p.Kind == OcgPromptKind.SelectUnselect)
                            {
                                var indices = new List<int>();
                                int targetCount = Math.Max(1, p.Min);
                                if (picks != null && pickIndex < picks.Length)
                                {
                                    while (indices.Count < targetCount && pickIndex < picks.Length)
                                    {
                                        uint want = picks[pickIndex++];
                                        int idx = p.Cards.FindIndex(c => c.Card.Code == want);
                                        if (idx >= 0 && !indices.Contains(idx)) indices.Add(idx);
                                    }
                                }
                                else if (pick != 0)
                                {
                                    int idx = p.Cards.FindIndex(c => c.Card.Code == pick);
                                    if (idx >= 0) indices.Add(idx);
                                }
                                for (int idx = 0; idx < p.Cards.Count && indices.Count < p.Min; idx++)
                                    if (!indices.Contains(idx)) indices.Add(idx);
                                duel.Respond(p.Select(indices.ToArray()));
                            }
                            else if (p.Kind == OcgPromptKind.YesNo || p.Kind == OcgPromptKind.EffectYesNo)
                            {
                                duel.Respond(yes ? p.Yes() : p.No());
                            }
                            else if (p.Kind == OcgPromptKind.Option)
                            {
                                duel.Respond(p.Choose(Math.Min(optionIndex, Math.Max(0, p.Values.Count - 1))));
                            }
                            else if (p.Kind == OcgPromptKind.SelectPosition)
                            {
                                duel.Respond(p.Position(OcgPosition.FaceUpAttack));
                            }
                            else
                            {
                                duel.Respond(OcgSimpleBot.Choose(p, 0, 0, null));
                            }
                        }
                        o += len;
                    }
                }
                if (verify != null)
                {
                    OcgLibrary.SetVirtualScript(name, verify);
                    Assert.IsTrue(duel.LoadScript(name), verify);
                }
                board.Read(duel, true);
                if (notices != null)
                    CollectionAssert.AreEqual(notices, received, setup);
            }
            finally
            {
                OcgLibrary.RemoveVirtualScript(name);
            }
        });
        return board.Players;
    }

    [Test]
    public void TrainersSkillCaressAndBonusRound()
    {
        // Standard round: 2 gendered monsters, tech=2 -> 1 hit each -> 600 damage
        var b1 = Play("h(79880) m(14558127,0,1) m(46986414,1,1)",
            new[] { Activate(79880) },
            notices: new[] { "duel:79880:caress", "duel:79880:caress" });
        Assert.AreEqual(7400, b1[1].LP);

        // With giant penis (EraDuelistAttack[0]=2500): repeats a second round -> 1200 damage
        var b2 = Play("EraDuelistAttack[0]=2500\nh(79880) m(14558127,0,1) m(46986414,1,1)",
            new[] { Activate(79880) },
            notices: new[] { "duel:79880:caress", "duel:79880:caress", "duel:79880:caress_bonus", "duel:79880:caress_bonus" });
        Assert.AreEqual(6800, b2[1].LP);
    }

    [Test]
    public void DuelIntruderSummonsDuelistAndBonusMagicalDick()
    {
        // Normal: summons 9990 in Attack Position
        var b1 = Play("h(79881)",
            new[] { Activate(79881) },
            notices: new[] { "duel:79881:entry" });
        Assert.IsTrue(b1[0].MZone.Any(c => c?.Code == 9990));
        Assert.IsFalse(b1[0].Hand.Any(c => c.Code == 79882));

        // Giant penis: also adds 79882 to hand
        var b2 = Play("EraDuelistAttack[0]=2500\nh(79881)",
            new[] { Activate(79881) },
            notices: new[] { "duel:79881:entry" });
        Assert.IsTrue(b2[0].MZone.Any(c => c?.Code == 9990));
        Assert.IsTrue(b2[0].Hand.Any(c => c.Code == 79882));
    }

    [Test]
    public void MagicalDickEquipsBoostsAndReacts()
    {
        // Equip 79882 to 9990 (with base ATK 1500 via UpdateDuelist): doubles to 3000 + piercing + End Phase react
        var b1 = Play(@"
Era.UpdateDuelist(0,1500,4,2,true)
m(9990,0,0) h(79882) d(14558127,1)",
            new Func<OcgPrompt, OcgReply>[] { Activate(79882), EndPhase },
            pick: 9990,
            notices: new[] { "duel:79882:react" },
            verify: @"
local duelist=Duel.GetFieldCard(0,LOCATION_MZONE,0)
assert(duelist and duelist:GetAttack()==3000, 'Expected 3000 ATK, got '..tostring(duelist and duelist:GetAttack()))
assert(duelist:IsHasEffect(EFFECT_PIERCE), 'Expected piercing')");
        Assert.IsTrue(b1[0].SZone.Any(c => c?.Code == 79882));

        // Giant penis (2500 ATK): triples to 7500 + opponent effect immunity + S/T indestructible
        Play(@"
Era.UpdateDuelist(0,2500,8,2,true)
EraDuelistAttack[0]=2500
m(9990,0,0) h(79882)",
            new[] { Activate(79882) },
            pick: 9990,
            verify: @"
local duelist=Duel.GetFieldCard(0,LOCATION_MZONE,0)
local eq=Duel.GetFieldCard(0,LOCATION_SZONE,0)
assert(duelist and duelist:GetAttack()==7500, 'Expected 7500 ATK, got '..tostring(duelist and duelist:GetAttack()))
assert(duelist:IsHasEffect(EFFECT_IMMUNE_EFFECT), 'Expected full immunity')
assert(eq and eq:IsHasEffect(EFFECT_INDESTRUCTABLE_EFFECT), 'Expected S/T indestructible')");
    }

    [Test]
    public void SexMatchBattleMutualBurnAndDummyFallback()
    {
        // Valid Female opponent: pays 2000 LP, deals mutual burn (600 each), emits match_female
        var b1 = Play("h(79883)",
            new[] { Activate(79883) },
            notices: new[] { "duel:79883:match_female" });
        Assert.AreEqual(5400, b1[0].LP);
        Assert.AreEqual(7400, b1[1].LP);

        // Dummy opponent (EraDuelistCode[1]=0): pays 2000 LP, emits no_target, 0 effect damage
        var b2 = Play("EraDuelistCode[1]=0\nh(79883)",
            new[] { Activate(79883) },
            notices: new[] { "duel:79883:no_target" });
        Assert.AreEqual(6000, b2[0].LP);
        Assert.AreEqual(8000, b2[1].LP);
    }

    [Test]
    public void YouganMaximumSummonImprisonsAndBurns()
    {
        // Maximum Summon 39547 + 2 E.R.A cards -> summons 139547, 139548, 139549 -> tributes opp monster,
        // transfers all 3 to opp field, bounces S/Ts, emits imprison_f; then activating 79881 triggers 139547 burn (+500 ATK, -500 opp LP).
        var b = Play("h(39547) h(79880) h(79883) h(79881) m(14558127,0,1) s(79884,0,1) d(14558127,1)",
            new Func<OcgPrompt, OcgReply>[] { Activate(39547), Activate(79881) },
            picks: new uint[] { 79880, 79883 },
            verify: @"
local core=Duel.GetFirstMatchingCard(function(c) return c:IsCode(139547) end,1,LOCATION_MZONE,0,nil)
assert(core and core:GetAttack()==3500, 'Expected 139547 ATK 3500 after opponent card activation, got '..tostring(core and core:GetAttack()))");
        Assert.IsTrue(b[1].MZone.Any(c => c?.Code == 139547), "139547 should be on opponent field");
        Assert.IsTrue(b[1].MZone.Any(c => c?.Code == 139548), "139548 should be on opponent field");
        Assert.IsTrue(b[1].MZone.Any(c => c?.Code == 139549), "139549 should be on opponent field");
        Assert.IsTrue(b[1].Hand.Any(c => c.Code == 79884), "Opponent S/T should be bounced to hand");
        Assert.AreEqual(7500, b[1].LP, "Opponent should take 500 burn from 139547");
    }

    [Test]
    public void YouganStandbyRevealAndSearchNonFemaleEra()
    {
        // On turn start Standby Phase, 39547 reveals itself; in Main Phase, ② adds non-Female E.R.A monster (39870) and shuffles 1 card back to Deck.
        var b = Play("h(39547) h(79880) d(39870) d(14558127)",
            new[] { Activate(39547) },
            pick: 79880,
            optionIndex: 0);
        Assert.IsTrue(b[0].Hand.Any(c => c.Code == 39870), "Should add non-Female E.R.A monster 39870");
        Assert.IsFalse(b[0].Hand.Any(c => c.Code == 79880), "Chosen card should be returned to Deck");
    }

    [Test]
    public void PresetDeckValid()
    {
        WithCatalog(() =>
        {
            string deckPath = Path.Combine(Mod, "Presets", "Decks", "ERAOCG", "EraYou.json");
            var deck = JObject.Parse(File.ReadAllText(deckPath));
            var main = (JArray)deck["main"];
            var extra = (JArray)deck["extra"];
            int mainCount = main.Sum(e => (int)e["copies"]);
            int extraCount = extra.Sum(e => (int)e["copies"]);
            EraCatalogChecks.CheckPresetSize(mainCount, extraCount, "EraYou");
            var catalog = MistEra.Duels.DuelCatalog.Current;
            foreach (var entry in main.Concat(extra))
            {
                int id = (int)entry["id"];
                Assert.IsTrue(catalog.AllCards.Any(c => c.id == id), "Missing preset card " + id);
            }
        });
    }
}
