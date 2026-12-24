using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public class OcgDotZinChecks
{
    static readonly string Root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
    static readonly string Mod = Path.Combine(Root, "Mods", "OcgScriptsEra");
    static readonly string OcgMod = Path.Combine(Root, "Mods", "OcgScripts");

    static void WithCatalog(Action check)
    {
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "Generic.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "OCGStaples.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "OCGLink.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "OCGSpells.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "Staples.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraGeneric.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraDotZin.json")));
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
EraGenderTable={[39820]=1,[39821]=1,[39822]=1,[39823]=1,[39824]=1,[14558127]=1,[46986414]=2,[37818794]=2,[65741786]=1}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function m(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_MZONE,seq or 0,pos or POS_FACEUP_ATTACK,true) end
local function fz(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,5,POS_FACEUP,true) end
local function s(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,seq or 0,pos or POS_FACEDOWN,true) end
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

    static Func<OcgPrompt, OcgReply> Attack(uint code) => p =>
    {
        int i = p.Attackers.FindIndex(c => c.Card.Code == code);
        Assert.GreaterOrEqual(i, 0, "Attack " + code);
        return p.Attack(i);
    };

    static OcgReply ToBattle(OcgPrompt p) => p.BattlePhase();

    static OcgPlayerBoard[] Play(string setup, Func<OcgPrompt, OcgReply>[] commands,
        uint trigger = 0, uint[] triggers = null, uint pick = 0, uint[] picks = null, string[] notices = null, string verify = null,
        Action<OcgPrompt> final = null, bool yes = true, int optionIndex = 0)
    {
        const string name = "dot_zin_scenario.lua";
        var board = new OcgBoard();
        var received = new List<string>();
        WithCatalog(() =>
        {
            OcgLibrary.SetVirtualScript(name, Setup + setup + "\nDebug.ReloadFieldEnd()");
            try
            {
                using var duel = OcgDuel.Create(39820);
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
                                else if (command > 0 && triggers != null && p.Activatable.Exists(a => Array.IndexOf(triggers, a.Card.Code) >= 0))
                                    duel.Respond(p.Chain(p.Activatable.FindIndex(a => Array.IndexOf(triggers, a.Card.Code) >= 0)));
                                else if (command > 0 && trigger != 0 && p.Activatable.Exists(a => a.Card.Code == trigger))
                                    duel.Respond(p.Chain(p.Activatable.FindIndex(a => a.Card.Code == trigger)));
                                else duel.Respond(p.Pass());
                            }
                            else if (p.Kind == OcgPromptKind.YesNo || p.Kind == OcgPromptKind.EffectYesNo)
                                duel.Respond(yes ? p.Yes() : p.No());
                            else if (p.Kind == OcgPromptKind.Option)
                                duel.Respond(p.Choose(Math.Min(optionIndex, p.Values.Count - 1)));
                            else if (p.Kind == OcgPromptKind.SelectCard && picks != null && pickIndex < picks.Length)
                            {
                                uint want = picks[pickIndex];
                                int idx = p.Cards.FindIndex(c => c.Card.Code == want);
                                if (idx >= 0) { pickIndex++; duel.Respond(p.Select(new[] { idx })); }
                                else duel.Respond(OcgSimpleBot.Choose(p, 0, 0, null));
                            }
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
    public void BlaMaGStealSummonRecoveryAndAtkBuff()
    {
        // BlaMaG discards 1, steals opp Dark Magician (becomes E.R.A), SS self to opp field (Touchable), recovers GA-Gir from GY.
        // Opp GY has 2 cards -> BlaMaG's ③ buffs p0's E.R.A monster (Dark Magician 2500 + 600 = 3100).
        var b = Play("h(39820) h(70368879) g(39824) m(46986414,0,1) g(14558127,1) g(23434538,1)",
            new[] { Activate(39820) },
            picks: new uint[] { 70368879, 46986414, 39824 },
            notices: new[] { "duel:39820:zin_steal", "duel:39820:zin_expose" },
            verify: @"
local dm=Duel.GetFieldCard(0,LOCATION_MZONE,0)
local bmg=Duel.GetFieldCard(1,LOCATION_MZONE,0)
assert(dm and dm:IsCode(46986414), 'DM not stolen')
assert(dm:GetAttack()==3100, 'Expected 3100 ATK, got '..dm:GetAttack())
assert(bmg and bmg:IsCode(39820) and bmg:IsHasEffect(EFFECT_ERA_TOUCH), 'BlaMaG not touchable on opp field')");
        Assert.IsTrue(b[0].Hand.Any(c => c.Code == 39824));
    }

    [Test]
    public void LovelyLabStealSummonAndTrapNegate()
    {
        // LovelyLab steals opp Dark Magician, SS self to opp field (Touchable), SS SSA-Raye from GY;
        // opp also has another .zin monster -> opp's face-up Trap is negated.
        var b = Play("h(39821) h(70368879) g(39823) m(46986414,0,1) m(39824,1,1) s(10045474,0,1,POS_FACEUP)",
            new[] { Activate(39821) },
            picks: new uint[] { 70368879, 46986414, 39823 },
            notices: new[] { "duel:39821:zin_steal", "duel:39821:zin_expose" },
            verify: @"
local lab=Duel.GetFieldCard(1,LOCATION_MZONE,0)
local tr=Duel.GetFieldCard(1,LOCATION_SZONE,0)
assert(lab and lab:IsCode(39821) and lab:IsHasEffect(EFFECT_ERA_TOUCH))
assert(tr and tr:IsDisabled(), 'Opp Trap should be negated while opp controls another .zin')");
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 46986414));
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 39823));
    }

    [Test]
    public void MasQurenaExSummonLocksAndEffectProtection()
    {
        // With no monsters on p0 field, MasQurena SS self to opp field (Touchable) and SS Dragoon from EX (negated, E.R.A, cannot be material, solo attack).
        var b = Play("h(39822) ex(37818794)",
            new[] { Activate(39822) },
            pick: 37818794,
            notices: new[] { "duel:39822:zin_expose", "duel:39822:zin_ex_summon" },
            verify: @"
local masq=Duel.GetFieldCard(1,LOCATION_MZONE,0)
local dg=Duel.GetFieldCard(0,LOCATION_MZONE,0)
assert(masq and masq:IsCode(39822) and masq:IsHasEffect(EFFECT_ERA_TOUCH))
assert(dg and dg:IsCode(37818794) and dg:IsDisabled(), 'Dragoon should be negated')
assert(dg:IsHasEffect(EFFECT_CANNOT_BE_LINK_MATERIAL), 'Dragoon cannot be material')
assert(dg:IsHasEffect(EFFECT_INDESTRUCTABLE_EFFECT), 'MasQurena protects E.R.A cards from effect destruction')");
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 37818794));
    }

    [Test]
    public void GAGirSummonAndZeroAtk()
    {
        // With LoveDo-Zin.net on field, GA-Gir SS self to opp field (Touchable) and zeroes BlaMaG's ATK.
        var b = Play("fz(79830) h(39824) m(39820,0,1)",
            new[] { Activate(39824) },
            pick: 39820,
            notices: new[] { "duel:39824:zin_expose", "duel:39824:zin_soften" },
            verify: @"
local bmg=Duel.GetFieldCard(1,LOCATION_MZONE,0)
local gag=Duel.GetFieldCard(1,LOCATION_MZONE,1)
assert(bmg and bmg:GetAttack()==0, 'BlaMaG ATK should be 0')
assert(gag and gag:IsCode(39824) and gag:IsHasEffect(EFFECT_ERA_TOUCH))");
        Assert.IsTrue(b[1].MZone.Any(c => c?.Code == 39824));
    }

    [Test]
    public void LoveDoZinFieldSearchTriggerAndMaterialLock()
    {
        // Activate LoveDo-Zin.net -> add GA-Gir -> SS GA-Gir to opp field -> Field triggers to add ZinUp.plz -> E.R.A monsters cannot be Link material.
        var b = Play("h(79830) d(39824) d(79831)",
            new[] { Activate(79830), Activate(39824) },
            trigger: 79830,
            picks: new uint[] { 39824, 39824, 79831 },
            verify: @"
local gag=Duel.GetFieldCard(1,LOCATION_MZONE,0)
assert(gag and gag:IsHasEffect(EFFECT_CANNOT_BE_LINK_MATERIAL), 'Field should lock E.R.A material')");
        Assert.IsTrue(b[0].SZone[5]?.Code == 79830);
        Assert.IsTrue(b[0].Hand.Any(c => c.Code == 79831));
    }

    [Test]
    public void ZinUpSummonsOpponentFemaleAsZin()
    {
        // With 2 .zin monsters in MZone, ZinUp pays 2500 LP and summons opp's Ash Blossom from opp Deck as a Touchable .zin monster.
        var b = Play("h(79831) m(39820,0,1) m(39824,1,1) d(14558127,1)",
            new[] { Activate(79831) },
            pick: 14558127,
            verify: @"
local ash=Duel.GetFieldCard(1,LOCATION_MZONE,2)
assert(ash and ash:IsCode(14558127), 'Ash not summoned')
assert(ash:IsSetCard(SET_DOT_ZIN), 'Ash should be treated as .zin')
assert(ash:IsHasEffect(EFFECT_ERA_TOUCH), 'Ash should be Touchable')
assert(ash:IsDisabled(), 'Ash effects should be negated')
assert(ash:IsHasEffect(EFFECT_CANNOT_CHANGE_POSITION), 'Ash cannot change position')
assert(ash:IsHasEffect(EFFECT_INDESTRUCTABLE_BATTLE), 'Ash cannot be destroyed by battle')");
        Assert.AreEqual(5500, b[0].LP);
    }

    [Test]
    public void DotZinActBattleTriggerFiresGenderBranch()
    {
        // MasQurena summons Male Dragoon (E.R.A) -> Dragoon attacks MasQurena.zin -> MasQurena survives battle and emits duel:39820:zin_act_male.
        var b = Play("h(39822) ex(37818794)",
            new Func<OcgPrompt, OcgReply>[] { Activate(39822), ToBattle, Attack(37818794) },
            pick: 37818794,
            notices: new[] { "duel:39822:zin_expose", "duel:39822:zin_ex_summon", "duel:39820:zin_act_male" });
        Assert.IsTrue(b[1].MZone.Any(c => c?.Code == 39822), "MasQurena.zin should survive battle with E.R.A monster");
    }

    [Test]
    public void PresetDeckValid()
    {
        WithCatalog(() =>
        {
            string deckPath = Path.Combine(Mod, "Presets", "Decks", "ERAOCG", "EraDotZin.json");
            var deck = JObject.Parse(File.ReadAllText(deckPath));
            var main = (JArray)deck["main"];
            var extra = (JArray)deck["extra"];
            int mainCount = main.Sum(e => (int)e["copies"]);
            int extraCount = extra.Sum(e => (int)e["copies"]);
            EraCatalogChecks.CheckPresetSize(mainCount, extraCount, "EraDotZin");
            var catalog = MistEra.Duels.DuelCatalog.Current;
            foreach (var entry in main.Concat(extra))
            {
                int id = (int)entry["id"];
                Assert.IsTrue(catalog.AllCards.Any(c => c.id == id), "Missing preset card " + id);
            }
        });
    }
}
