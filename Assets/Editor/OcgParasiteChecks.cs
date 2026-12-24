using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public class OcgParasiteChecks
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
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "Branded.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "WhiteForestAzamina.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "Dogmatika.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "Shaddoll.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "Gusto.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "TournamentPool.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "CenturIon.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "OCGXyz.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "Exosister.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraGeneric.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraCrossSupport.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraSlaveTokens.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraParasite.json")));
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
EraGenderTable={[59540]=1,[95515789]=1,[45883110]=1,[72270339]=1,[48654323]=1,[8841431]=1,[42741437]=1,[33698022]=1,[94977269]=1}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function m(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_MZONE,seq or 0,pos or POS_FACEUP_ATTACK,true) end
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

    static OcgReply EndTurn(OcgPrompt p) => p.EndPhase();

    static OcgPlayerBoard[] Play(string setup, Func<OcgPrompt, OcgReply>[] commands,
        uint trigger = 0, uint[] triggers = null, uint pick = 0, uint[] picks = null, string[] notices = null, string verify = null,
        Action<OcgPrompt> final = null, bool yes = true, int optionIndex = 0)
    {
        const string name = "parasite_scenario.lua";
        var board = new OcgBoard();
        var received = new List<string>();
        WithCatalog(() =>
        {
            OcgLibrary.SetVirtualScript(name, Setup + setup + "\nDebug.ReloadFieldEnd()");
            try
            {
                using var duel = OcgDuel.Create(39601);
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
    public void DarkParasiteFusionerSummonsQueenEquipsAndReacts()
    {
        // Control Female Cartesia -> 39601 SS from hand -> ② Fusion Summons 59540 Parasite Queen -> ③ equips 39601 (+500 ATK, +300 DEF, SET_PARASITE) -> End Phase reaction.
        var b = Play("m(95515789,0) h(39601) ex(59540) d(23434538,0) d(23434538,1)",
            new Func<OcgPrompt, OcgReply>[] { Activate(39601), EndTurn },
            trigger: 39601,
            notices: new[] { "duel:39601:equip", "duel:39601:reaction" },
            verify: @"
local q=Duel.GetMatchingGroup(Card.IsCode,0,LOCATION_MZONE,0,nil,59540):GetFirst()
local eq=Duel.GetMatchingGroup(Card.IsCode,0,LOCATION_SZONE,0,nil,39601):GetFirst()
assert(q, 'Parasite Queen not on field')
assert(eq and eq:GetEquipTarget()==q, '39601 not equipped to Queen')
assert(q:GetAttack()==2600, 'Expected 1800+300+500=2600 ATK, got '..q:GetAttack())
assert(q:GetDefense()==2800, 'Expected 2500+300=2800 DEF, got '..q:GetDefense())");
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 59540));
    }

    [Test]
    public void ParasiteSynchronModulatesSummonsWithTunerAndEquips()
    {
        // Control Lv4 Female Tuner Cartesia -> 39602 SS from hand -> ② reveals Lv8 Primera Primus, becomes Lv4 Spellcaster LIGHT -> Synchro Summons 8841431 (using 39602 as non-Tuner) -> ③ equips 39602.
        var b = Play("m(95515789,0) h(39602) ex(8841431) d(23434538,0) d(23434538,1)",
            new Func<OcgPrompt, OcgReply>[] { Activate(39602), EndTurn },
            trigger: 39602,
            notices: new[] { "duel:39602:equip", "duel:39602:reaction" },
            verify: @"
local syn=Duel.GetMatchingGroup(Card.IsCode,0,LOCATION_MZONE,0,nil,8841431):GetFirst()
local eq=Duel.GetMatchingGroup(Card.IsCode,0,LOCATION_SZONE,0,nil,39602):GetFirst()
assert(syn, 'Primera Primus not Synchro Summoned')
assert(eq and eq:GetEquipTarget()==syn, '39602 not equipped to Primera Primus')
assert(syn:IsSetCard(SET_PARASITE), 'Equipped Synchro should be treated as Parasite')
assert(syn:GetAttack()==3100, 'Expected 2600+500=3100 ATK, got '..syn:GetAttack())");
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 8841431));
    }

    [Test]
    public void ParasiteXyzAlignsLevelsSummonsEquipsAndAddsMaterial()
    {
        // Control Lv4 Female Cartesia -> 39603 SS from hand -> ② reveals Rank 4 Exosister Mikailis -> Xyz Summons 42741437 -> granted ③ equips 39603 from overlay and attaches 1 Xyz Material.
        var b = Play("m(95515789,0) h(39603) ex(42741437)",
            new[] { Activate(39603) },
            triggers: new uint[] { 39603, 42741437 },
            notices: new[] { "duel:39603:equip" },
            verify: @"
local xyz=Duel.GetMatchingGroup(Card.IsCode,0,LOCATION_MZONE,0,nil,42741437):GetFirst()
local eq=Duel.GetMatchingGroup(Card.IsCode,0,LOCATION_SZONE,0,nil,39603):GetFirst()
assert(xyz, 'Mikailis not Xyz Summoned')
assert(eq and eq:GetEquipTarget()==xyz, '39603 not equipped to Mikailis')
assert(xyz:IsSetCard(SET_PARASITE), 'Equipped Xyz should be treated as Parasite')
assert(xyz:GetAttack()==3000, 'Expected 2500+500=3000 ATK, got '..xyz:GetAttack())
assert(xyz:GetOverlayCount()==2, 'Expected 2 Xyz materials (Cartesia + added token), got '..xyz:GetOverlayCount())");
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 42741437));
    }

    [Test]
    public void ParasiteRitualTributesSelfRitualSummonsFromGYAndEquips()
    {
        // Control Female Cartesia, 48654323 White Relic of Dogmatika in GY -> 39604 SS from hand -> ② Tributes self, Ritual Summons 48654323 -> ③ equips 39604 from GY.
        var b = Play("m(95515789,0) h(39604) g(48654323)",
            new[] { Activate(39604) },
            trigger: 39604,
            notices: new[] { "duel:39604:equip" },
            verify: @"
local rit=Duel.GetMatchingGroup(Card.IsCode,0,LOCATION_MZONE,0,nil,48654323):GetFirst()
local eq=Duel.GetMatchingGroup(Card.IsCode,0,LOCATION_SZONE,0,nil,39604):GetFirst()
assert(rit, 'White Relic not Ritual Summoned')
assert(eq and eq:GetEquipTarget()==rit, '39604 not equipped to White Relic')
assert(rit:IsSetCard(SET_PARASITE), 'Equipped Ritual should be treated as Parasite')
assert(rit:GetAttack()==1000, 'Expected 500+500=1000 ATK, got '..rit:GetAttack())
assert(rit:GetDefense()==2800, 'Expected 2500+300=2800 DEF, got '..rit:GetDefense())");
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 48654323));
    }

    [Test]
    public void ParasiteAdvanceLocksMaterialsRevivesFromGYAndSummonsEquipAndReplacesDestruction()
    {
        // 39605 in GY + Lv7 Female Diabellstar in hand + Dark Hole (53129443) in hand:
        // ② revives 39605 -> ③ Tributes 39605, Normal Summons Diabellstar without Tributing, equips 39605 -> Dark Hole destroys 39605 instead so Diabellstar survives!
        var b = Play("g(39605) h(72270339) h(53129443)",
            new[] { Activate(39605), Activate(39605), Activate(53129443) },
            notices: new[] { "duel:39605:equip" },
            verify: @"
local dia=Duel.GetMatchingGroup(Card.IsCode,0,LOCATION_MZONE,0,nil,72270339):GetFirst()
local p=Duel.GetMatchingGroup(Card.IsCode,0,LOCATION_GRAVE,0,nil,39605):GetFirst()
assert(dia, 'Diabellstar should survive Dark Hole via 39605 destruction replacement')
assert(p, '39605 should have been destroyed instead and sent to GY')");
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 72270339));
    }

    [Test]
    public void ParasiteAdvanceHasAllMaterialLocksOnField()
    {
        Play("g(39605)",
            new[] { Activate(39605) },
            verify: @"
local p=Duel.GetMatchingGroup(Card.IsCode,0,LOCATION_MZONE,0,nil,39605):GetFirst()
assert(p, '39605 not on field')
assert(p:IsHasEffect(EFFECT_UNRELEASABLE_SUM), 'Missing Tribute Summon lock')
assert(p:IsHasEffect(EFFECT_CANNOT_BE_FUSION_MATERIAL), 'Missing Fusion lock')
assert(p:IsHasEffect(EFFECT_CANNOT_BE_SYNCHRO_MATERIAL), 'Missing Synchro lock')
assert(p:IsHasEffect(EFFECT_CANNOT_BE_XYZ_MATERIAL), 'Missing Xyz lock')
assert(p:IsHasEffect(EFFECT_CANNOT_BE_LINK_MATERIAL), 'Missing Link lock')");
    }

    [Test]
    public void PresetDeckValid()
    {
        WithCatalog(() =>
        {
            string deckPath = Path.Combine(Mod, "Presets", "Decks", "ERAOCG", "EraParasite.json");
            var deck = JObject.Parse(File.ReadAllText(deckPath));
            var main = (JArray)deck["main"];
            var extra = (JArray)deck["extra"];
            int mainCount = main.Sum(e => (int)e["copies"]);
            int extraCount = extra.Sum(e => (int)e["copies"]);
            EraCatalogChecks.CheckPresetSize(mainCount, extraCount, "EraParasite");
            var catalog = MistEra.Duels.DuelCatalog.Current;
            foreach (var entry in main.Concat(extra))
            {
                int id = (int)entry["id"];
                Assert.IsTrue(catalog.AllCards.Any(c => c.id == id), "Missing preset card " + id);
            }
        });
    }
}
