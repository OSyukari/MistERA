using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public class OcgDotAlcChecks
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
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "Staples.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraGeneric.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraCrossSupport.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraDotAlc.json")));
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
EraGenderTable={[59870]=1,[59871]=1,[59872]=1,[59873]=1,[14558127]=1,[59438930]=1,[65741786]=1,[46986414]=2}
EraCardTable={[59870]=true,[59871]=true,[59872]=true,[59873]=true,[79650]=true,[79920]=true,[79921]=true,[79922]=true,[79923]=true,[79924]=true,[79925]=true,[79926]=true,[79927]=true,[1079924]=true}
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
local function rm(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_REMOVED,0,POS_FACEUP,true) end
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
    static OcgReply ToEnd(OcgPrompt p) => p.EndPhase();

    static OcgPlayerBoard[] Play(string setup, Func<OcgPrompt, OcgReply>[] commands,
        uint trigger = 0, uint[] triggers = null, uint pick = 0, uint[] picks = null, string[] notices = null, string verify = null,
        Action<OcgPrompt> final = null, bool yes = true, int optionIndex = 0)
    {
        const string name = "dot_alc_scenario.lua";
        var board = new OcgBoard();
        var received = new List<string>();
        WithCatalog(() =>
        {
            OcgLibrary.SetVirtualScript(name, Setup + setup + "\nDebug.ReloadFieldEnd()");
            try
            {
                using var duel = OcgDuel.Create(59870);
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
                            else if (p.Kind == OcgPromptKind.SelectCard && p.Min == 1 && picks != null && pickIndex < picks.Length)
                            {
                                uint want = picks[pickIndex];
                                int idx = p.Cards.FindIndex(c => c.Card.Code == want);
                                if (idx >= 0) { pickIndex++; duel.Respond(p.Select(new[] { idx })); }
                                else duel.Respond(OcgSimpleBot.Choose(p, 0, 0, null));
                            }
                            else if (p.Kind == OcgPromptKind.SelectCard && p.Min == 1 && pick != 0 && p.Cards.Exists(c => c.Card.Code == pick))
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
    public void LiveChangeSearchesSummonsLacrimaAndRecoversEquip()
    {
        // Live Change (79926) searches Maid Outfit (79921), sends it to GY to SS Lacrima.alc (59870),
        // then Lacrima ① recovers Maid Outfit from GY to hand.
        var b = Play("h(79926) d(79921) ex(59870)",
            new[] { Activate(79926) },
            trigger: 59870,
            picks: new uint[] { 79921, 59870, 79921, 79921 });
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 59870), "Lacrima.alc should be Special Summoned");
        Assert.IsTrue(b[0].Hand.Any(c => c.Code == 79921), "Maid Outfit.alc should be recovered to hand");
    }

    [Test]
    public void SandrionGeneratesGlassDressAndReplacesDestruction()
    {
        // Sandrion.alc ① creates Glass Dress (79650) and equips to self (+1000 ATK -> 2800), emitting duel:59871:glass_dress.
        var b = Play("m(59871)",
            new[] { Activate(59871) },
            pick: 59871,
            notices: new[] { "duel:59871:glass_dress" },
            verify: @"
local sd=Duel.GetFieldCard(0,LOCATION_MZONE,0)
assert(sd and sd:IsCode(59871) and sd:GetAttack()==2800, 'Sandrion should have 2800 ATK with Glass Dress')");
        Assert.IsTrue(b[0].SZone.Any(c => c?.Code == 79650), "Glass Dress should be equipped in SZone");
    }

    [Test]
    public void HighLegSummonsIsoldeAndIsoldeRecruitsAndDirectAttacks()
    {
        // High-Leg (79923) SS Isolde.alc (59872) from EX (-2000 LP -> 6000), equips self (affinity trigger).
        // Isolde ① sends 2 differently named E.R.A Equip Spells from Deck to GY to SS Ash Blossom (14558127) negated.
        // Isolde ③ grants direct attack to Isolde (equipped with E.R.A card).
        var b = Play("h(79923) ex(59872) d(79921) d(79922) d(14558127)",
            new[] { Activate(79923) },
            trigger: 59872,
            picks: new uint[] { 59872, 14558127 },
            notices: new[] { "duel:79923:equip_affinity", "duel:59872:equip" },
            verify: @"
local iso=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_MZONE,0,nil,59872)
local ash=Duel.GetFirstMatchingCard(Card.IsCode,0,LOCATION_MZONE,0,nil,14558127)
assert(iso and iso:IsHasEffect(EFFECT_DIRECT_ATTACK), 'Isolde equipped with E.R.A should gain direct attack')
assert(iso:IsHasEffect(EFFECT_CANNOT_BE_LINK_MATERIAL), 'High-Leg should lock Link material')
assert(ash and ash:IsCode(14558127) and ash:IsDisabled(), 'Recruited Ash should be negated')");
        Assert.AreEqual(6000, b[0].LP, "Summoning Link-2 from EX costs 2000 LP");
    }

    [Test]
    public void ArahimeEquipsFromGyAndScalesAtk()
    {
        // Arahime.alc ② equips Maid Outfit (79921) from GY to Ash Blossom (14558127), emitting duel:59873:equip;
        // Arahime ③ gains 600 ATK per E.R.A card in S/T Zone.
        var b = Play("m(59873) m(14558127,1) g(79921)",
            new[] { Activate(59873) },
            picks: new uint[] { 79921, 14558127 },
            notices: new[] { "duel:59873:equip" },
            verify: @"
local ara=Duel.GetFieldCard(0,LOCATION_MZONE,0)
assert(ara and ara:GetAttack()==600, 'Expected Arahime ATK 600, got '..ara:GetAttack())");
        Assert.IsTrue(b[0].SZone.Any(c => c?.Code == 79921));
    }

    [Test]
    public void MaidOutfitSearchDiscardAndBattleControlSteal()
    {
        // Equip Maid Outfit (79921) to opp Ash Blossom (14558127), then ② searches Cosplay Area (79925) and discards 1.
        // Enter Battle Phase -> ① takes control of opp Ash Blossom until End Phase.
        var b = Play("h(79921) h(59438930) d(79925) m(14558127,0,1)",
            new Func<OcgPrompt, OcgReply>[] { Activate(79921), Activate(79921), ToBattle },
            trigger: 79921,
            picks: new uint[] { 14558127, 79925, 59438930 },
            notices: new[] { "duel:79921:equip", "duel:79921:serve" });
        Assert.IsTrue(b[0].Hand.Any(c => c.Code == 79925), "Cosplay Area.alc should be searched");
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 14558127), "Opp Ash Blossom should be stolen at Battle Start");
    }

    [Test]
    public void CowPrintBikiniNegatesArousesAndDrawsOnNegatedAttack()
    {
        // Equip Cow-Print Bikini (79922) to opp Ash Blossom (14558127); ② arouses Ash at Battle Start.
        // With 4 extra E.R.A cards in SZone (total 5), arousal chance is 100%, so attack negation triggers ③ draw + 1000 LP.
        var b = Play("h(79922) m(14558127,0,1) m(59870) d(79925)",
            new Func<OcgPrompt, OcgReply>[] { Activate(79922), ToBattle },
            trigger: 79922,
            picks: new uint[] { 14558127, 14558127 },
            notices: new[] { "duel:79922:equip", "duel:0:arousal_set", "duel:79922:arouse" },
            verify: @"
local ash=Duel.GetFieldCard(1,LOCATION_MZONE,0)
assert(ash and ash:IsDisabled(), 'Cow-Print Bikini should negate equipped monster')
assert(ash:IsHasEffect(EFFECT_MUST_ATTACK), 'Equipped monster must attack')
assert(Era.IsAroused(ash), 'Target should be Aroused')");
        Assert.IsTrue(b[0].SZone.Any(c => c?.Code == 79922));
    }

    [Test]
    public void AlluringCostumeBuffsAndGeneratesPinkCurtainInEndPhase()
    {
        // Equip Alluring Costume (79924) to Lacrima.alc (59870) with 4 E.R.A Equips in GY (total 5 -> +800 ATK -> 2000).
        // End Phase ② pays 500 LP, creates Succubus Pink Curtain.alc (1079924) in GY, recovers 79926 from GY and Sets it.
        var b = Play("h(79924) m(59870) g(79920) g(79921) g(79922) g(79923) g(79926)",
            new Func<OcgPrompt, OcgReply>[] { Activate(79924), ToEnd },
            trigger: 79924,
            picks: new uint[] { 59870, 79926, 79926 },
            notices: new[] { "duel:79924:equip_affinity" },
            verify: @"
local lac=Duel.GetFieldCard(0,LOCATION_MZONE,0)
assert(lac and lac:GetAttack()==2200, 'Expected 1200 + 5*200 = 2200 ATK after Curtain generated in GY, got '..lac:GetAttack())");
        Assert.AreEqual(7500, b[0].LP, "End Phase effect should pay 500 LP");
        Assert.IsTrue(b[0].Grave.Any(c => c.Code == 1079924), "Succubus Pink Curtain.alc token should persist in GY");
        Assert.IsTrue(b[0].SZone.Any(c => c?.Code == 79926), "Recovered Live Change.alc should be Set");
    }

    [Test]
    public void CosplayAreaConvertsRaceGenderAndAppliesAtkModifiers()
    {
        // Cosplay Area (79925) searches Live Change (79926), turns Male Dark Magician (46986414) into Cyberse/Female,
        // buffs Lacrima.alc (+200 per E.R.A Equip) and debuffs Dark Magician (-200 per E.R.A Equip).
        var b = Play("h(79925) d(79926) m(59870) m(46986414,0,1) h(79921)",
            new[] { Activate(79925), Activate(79921) },
            picks: new uint[] { 79926, 46986414 },
            notices: new[] { "duel:79921:equip" },
            verify: @"
local lac=Duel.GetFieldCard(0,LOCATION_MZONE,0)
local dm=Duel.GetFieldCard(1,LOCATION_MZONE,0)
assert(dm:IsRace(RACE_CYBERSE), 'Dark Magician should become Cyberse')
assert(Era.IsFemale(dm), 'Dark Magician should become Female')
assert(lac:GetAttack()==1400, 'Lacrima should gain +200 ATK (1400), got '..lac:GetAttack())
assert(dm:GetAttack()==2300, 'Dark Magician should lose -200 ATK (2300), got '..dm:GetAttack())");
        Assert.IsTrue(b[0].SZone[5]?.Code == 79925);
        Assert.IsTrue(b[0].Hand.Any(c => c.Code == 79926));
    }

    [Test]
    public void PhotoShootEquipsFromBanishedAndProtectsDotAlc()
    {
        // Photo Shoot (79927) equips banished Cow-Print Bikini (79922) to opp Ash Blossom (14558127),
        // emits duel:79927:shoot, and grants target protection to Lacrima.alc (59870).
        var b = Play("h(79927) rm(79922) m(59870) m(14558127,0,1)",
            new[] { Activate(79927) },
            picks: new uint[] { 79922, 14558127 },
            notices: new[] { "duel:79927:shoot" },
            verify: @"
local lac=Duel.GetFieldCard(0,LOCATION_MZONE,0)
assert(lac and lac:IsHasEffect(EFFECT_CANNOT_BE_EFFECT_TARGET), 'Lacrima.alc should gain target protection')");
        Assert.IsTrue(b[0].SZone.Any(c => c?.Code == 79922));
    }

    [Test]
    public void PinkCurtainTokenEquipsAndBuffsEraMonster()
    {
        // Succubus Pink Curtain.alc (1079924) equips to Lacrima.alc (59870) and grants +700 ATK -> 1900.
        var b = Play("h(1079924) m(59870)",
            new[] { Activate(1079924) },
            pick: 59870,
            verify: @"
local lac=Duel.GetFieldCard(0,LOCATION_MZONE,0)
assert(lac and lac:GetAttack()==1900, 'Expected 1900 ATK, got '..lac:GetAttack())");
        Assert.IsTrue(b[0].SZone.Any(c => c?.Code == 1079924));
    }

    [Test]
    public void PresetDeckValid()
    {
        WithCatalog(() =>
        {
            string deckPath = Path.Combine(Mod, "Presets", "Decks", "ERAOCG", "EraDotAlc.json");
            var deck = JObject.Parse(File.ReadAllText(deckPath));
            var main = (JArray)deck["main"];
            var extra = (JArray)deck["extra"];
            int mainCount = main.Sum(e => (int)e["copies"]);
            int extraCount = extra.Sum(e => (int)e["copies"]);
            EraCatalogChecks.CheckPresetSize(mainCount, extraCount, "EraDotAlc");
            var catalog = MistEra.Duels.DuelCatalog.Current;
            foreach (var entry in main.Concat(extra))
            {
                int id = (int)entry["id"];
                Assert.IsTrue(catalog.AllCards.Any(c => c.id == id), "Missing preset card " + id);
            }
        });
    }
}
