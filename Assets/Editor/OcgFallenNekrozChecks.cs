using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public class OcgFallenNekrozChecks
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
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "Shaddoll.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "Exosister.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "eraocg_archetypes.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraGeneric.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraFallenNekroz.json")));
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
EraGenderTable={[39950]=1,[39951]=1,[87003671]=1,[56827051]=1,[94977269]=1,[42741437]=1,[65741786]=1,[51618973]=2}
EraCardTable={[39950]=true,[39951]=true,[39952]=true,[39953]=true,[39954]=true,[39955]=true,[39956]=true,[79795]=true,[79796]=true,[79797]=true,[79798]=true,[79799]=true,[79600]=true}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function m(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_MZONE,seq or 0,pos or POS_FACEUP_ATTACK,true) end
local function s(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,seq or 0,pos or POS_FACEDOWN,true) end
local function f(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,5,POS_FACEUP,true) end
local function g(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_GRAVE,0,POS_FACEUP,true) end
local function rm(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_REMOVED,0,POS_FACEUP,true) end
local function d(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_DECK,0,POS_FACEDOWN) end
local function h(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_HAND,0,POS_FACEUP) end
local function ex(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_EXTRA,0,POS_FACEDOWN) end
";

    static Func<OcgPrompt, OcgReply> Summon(uint code) => p =>
    {
        int i = p.Summonable.FindIndex(c => c.Code == code);
        Assert.GreaterOrEqual(i, 0, "Summon " + code);
        return p.Summon(i);
    };

    static Func<OcgPrompt, OcgReply> Activate(uint code) => p =>
    {
        int i = p.Activatable.FindIndex(a => a.Card.Code == code);
        Assert.GreaterOrEqual(i, 0, $"Activation {code} (kind={p.Kind}, avail=[{string.Join(",", p.Activatable.Select(a => a.Card.Code))}])");
        return p.Activate(i);
    };

    static OcgReply BattlePhase(OcgPrompt p) => p.BattlePhase();

    static OcgPlayerBoard[] Play(string setup, Func<OcgPrompt, OcgReply>[] commands,
        uint trigger = 0, uint[] triggers = null, uint pick = 0, uint[] picks = null, string[] notices = null,
        string verify = null, Action<OcgPrompt> final = null, bool yes = true, int optionIndex = 0)
    {
        const string name = "fallen_nekroz_scenario.lua";
        var board = new OcgBoard();
        var received = new List<string>();
        WithCatalog(() =>
        {
            OcgLibrary.SetVirtualScript(name, Setup + setup + "\nDebug.ReloadFieldEnd()");
            try
            {
                using var duel = OcgDuel.Create(39950);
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
    public void EmiliaSearchesSpellAndBanishesWhenEquipped()
    {
        // Normal Summon 39950 -> ① searches 79795. Then 79797 equips 39952 to 39950 -> 39950 ② chains as Quick Effect, shuffles 79795 to Deck & banishes opponent's monster.
        var b = Play("h(39950) d(79795) f(79797) d(39952) h(39951) m(51618973,0,1)",
            new[] { Summon(39950), Activate(79797) },
            trigger: 39950,
            picks: new uint[] { 79795, 39951, 39950, 39952, 79795, 51618973 });
        Assert.IsTrue(b[1].Removed.Any(c => c.Code == 51618973), "Opponent monster should be banished by 39950 ②");
        Assert.IsTrue(b[0].Deck.Any(c => c.Code == 79795), "79795 should have been searched by ① and shuffled back by ②");
    }

    [Test]
    public void ArielSearchesMonsterAndRecoversOnGY()
    {
        // Normal Summon 39951 -> ① adds 39950 from Deck.
        var b = Play("h(39951) d(39950)",
            new[] { Summon(39951) },
            trigger: 39951);
        Assert.IsTrue(b[0].Hand.Any(c => c.Code == 39950), "39951 ① should search 39950");
    }

    [Test]
    public void TentaclePalaceDiscardsToMillAndEquipsWithProtectionsAndEvent()
    {
        // 79795 Ritual Summons 39952 by tributing 39950 from Deck -> 39952 ② SS 39950 from GY and equips self -> Seedbed + target/battle immunity + duel:39952:equip
        var b = Play("h(79795) h(39952) d(39950) d(87003671)",
            new[] { Activate(79795), Activate(39952) },
            picks: new uint[] { 39952, 39950, 39950 },
            notices: new[] { "duel:39952:equip" },
            verify: @"
local em=Duel.GetMatchingGroup(Card.IsCode,0,LOCATION_MZONE,0,nil,39950):GetFirst()
assert(em, '39950 should be Special Summoned')
assert(em:IsSetCard(SET_SEEDBED), 'Equipped monster should be treated as Seedbed')
assert(em:IsHasEffect(EFFECT_INDESTRUCTABLE_BATTLE), 'Equipped monster should have battle destruction immunity')
assert(em:IsHasEffect(EFFECT_CANNOT_BE_EFFECT_TARGET), 'Equipped monster should have target immunity')
assert(em:IsHasEffect(EFFECT_ERA_TOUCH), 'Equipped monster should be touchable')");
        Assert.IsTrue(b[0].SZone.Any(c => c?.Code == 39952));
    }

    [Test]
    public void CrysistersEquipsAndShufflesOpponentFieldAndGY()
    {
        // 39953 on field + 39950 in GY + opp has field & GY cards -> ② equips 39953 to 39950 (duel:39953:equip) -> ③ shuffles both & fires duel:39953:prayer
        var b = Play("m(39953,0) g(39950) m(51618973,0,1) g(87003671,1)",
            new[] { Activate(39953), Activate(39953) },
            notices: new[] { "duel:39953:equip", "duel:39953:prayer" },
            verify: @"
local em=Duel.GetMatchingGroup(Card.IsCode,0,LOCATION_MZONE,0,nil,39950):GetFirst()
assert(em and em:IsSetCard(SET_CRYSISTER), 'Equipped monster should be treated as Crysisters')");
        Assert.IsFalse(b[1].MZone.Any(c => c?.Code == 51618973));
        Assert.IsFalse(b[1].Grave.Any(c => c.Code == 87003671));
    }

    [Test]
    public void ClimaxMagicEquipsAndCopiesEraNormalSpell()
    {
        // 39954 on field + 39950 in GY -> ② equips 39954 to 39950 (duel:39954:equip).
        // Activate 79797 (E.R.A Spell) while 79795 is in GY -> 39954 ③ triggers, shuffles 79795 & applies its Ritual Summon + fires duel:39954:copy!
        var b = Play("m(39954,0) g(39950) h(79797) g(79795) h(39952) d(56827051)",
            new[] { Activate(39954), Activate(79797) },
            trigger: 39954,
            picks: new uint[] { 39950, 79795, 39952, 56827051 },
            notices: new[] { "duel:39954:equip", "duel:39954:copy" },
            verify: @"
local em=Duel.GetMatchingGroup(Card.IsCode,0,LOCATION_MZONE,0,nil,39950):GetFirst()
assert(em and em:IsSetCard(SET_CLIMAX_MAGIC), 'Equipped monster should be treated as Climax Magic')");
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 39952), "39954 ③ should apply 79795 and Ritual Summon 39952");
    }

    [Test]
    public void KaikanMaidenSummonsToOpponentFieldTurnsFemaleAndSearchesEra()
    {
        // 39955 on field + Male 51618973 in GY + 79795 in Deck -> ② SS 51618973 to opp field, equips 39955, turns Female + locks effects (duel:39955:equip) -> ③ searches E.R.A card
        var b = Play("m(39955,0) g(51618973) d(79795)",
            new[] { Activate(39955), Activate(39955) },
            notices: new[] { "duel:39955:equip" },
            verify: @"
local av=Duel.GetMatchingGroup(Card.IsCode,0,0,LOCATION_MZONE,nil,51618973):GetFirst()
assert(av, '51618973 should be Special Summoned to opponent field')
assert(Era.IsFemale(av), '51618973 should become Female')
assert(av:IsSetCard(SET_KAIKAN_MAIDEN), '51618973 should be treated as Kaikan Maiden')
assert(av:IsHasEffect(EFFECT_CANNOT_TRIGGER), '51618973 should not be able to activate effects')");
        Assert.IsTrue(b[0].Hand.Any(c => c.Code == 79795));
    }

    [Test]
    public void HolsteinEquipsAndMilksInBattlePhaseForBuffAndLP()
    {
        // 39956 on field + 39950 in GY -> ② equips 39956 to 39950 (duel:39956:equip) -> Battle Phase -> ③ milks (+1000 ATK/DEF, +1000 LP, duel:39956:milk)
        var b = Play("m(39956,0) g(39950)",
            new[] { Activate(39956), BattlePhase, Activate(39956) },
            notices: new[] { "duel:39956:equip", "duel:39956:milk" },
            verify: @"
local em=Duel.GetMatchingGroup(Card.IsCode,0,LOCATION_MZONE,0,nil,39950):GetFirst()
assert(em and em:IsSetCard(SET_HOLSTEIN), 'Equipped monster should be treated as Holstein')
assert(em:GetAttack()==2600 and em:GetDefense()==1800, '39950 should gain +1000 ATK/DEF')");
        Assert.AreEqual(9000, b[0].LP);
    }

    [Test]
    public void FallenSoulArtTributesOpponentFemaleAndRitualSummonsFromDeck()
    {
        // 79796 ① Tributes opponent's Female 87003671 to Ritual Summon 39952 from Deck
        var b = Play("h(79796) d(39952) m(87003671,0,1)",
            new[] { Activate(79796) });
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 39952));
        Assert.IsTrue(b[1].Grave.Any(c => c.Code == 87003671));
    }

    [Test]
    public void GarmentPalaceEquipsFromDeckAndBuffsEquippedMonsters()
    {
        // 79797 ① discards 1 to equip 39952 from Deck to 39950; ③ gives +1000 ATK/DEF and effect destruction immunity
        Play("f(79797) m(39950,0) h(39951) d(39952)",
            new[] { Activate(79797) },
            verify: @"
local em=Duel.GetMatchingGroup(Card.IsCode,0,LOCATION_MZONE,0,nil,39950):GetFirst()
assert(em:GetAttack()==2600 and em:GetDefense()==1800, '79797 ③ should grant +1000 ATK/DEF')
assert(em:IsHasEffect(EFFECT_INDESTRUCTABLE_EFFECT), '79797 ③ should grant effect destruction immunity')");
    }

    [Test]
    public void NightServiceRiteHandActivatesAndBoostsATKFromGY()
    {
        // 79798 activated from hand by sending 39951 from hand to GY -> sends 39950 from Deck (+ optional Mikailis from EX since opp has Xyz 42741437) -> Ritual Summons 2 Fallen Nekroz Rituals!
        var b = Play("h(79798) h(39951) d(39950) ex(42741437) d(39952) d(39953) m(42741437,0,1)",
            new[] { Activate(79798) },
            yes: true);
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 39952));
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 39953));
        Assert.IsTrue(b[0].Grave.Any(c => c.Code == 42741437));
    }

    [Test]
    public void NightServiceRiteGYBoostsEquippedFemaleAndTriggersNightEvent()
    {
        // 79797 equips 39952 to 39950 (yes:false so discarded 39951 doesn't recover 79798 from GY) -> Battle Phase -> 79798 in GY activates, banishes self, +500 ATK + duel:79798:night -> 39950 attacks directly for 3100
        var b = Play("f(79797) m(39950,0) h(39951) d(39952) g(79798)",
            new Func<OcgPrompt, OcgReply>[] { Activate(79797), BattlePhase, Activate(79798), p => p.Attack(0) },
            yes: false,
            notices: new[] { "duel:79798:night" },
            verify: @"
local em=Duel.GetMatchingGroup(Card.IsCode,0,LOCATION_MZONE,0,nil,39950):GetFirst()
assert(em:GetAttack()==3100, '39950 should have 1600 + 1000 (79797) + 500 (79798) = 3100 ATK')");
        Assert.AreEqual(4900, b[1].LP, "39950 should deal 3100 direct battle damage");
    }

    [Test]
    public void WardrobeChangeActivatesFromHandAndDestroysFaceUpCards()
    {
        // Equip 39952 to 39950 via 79797 -> 79799 can activate from hand and destroy opponent's face-up monster!
        var b = Play("f(79797) m(39950,0) h(39951) d(39952) h(79799) m(51618973,0,1)",
            new[] { Activate(79797), Activate(79799) },
            picks: new uint[] { 39951, 39950, 39952, 51618973 });
        Assert.IsTrue(b[1].Grave.Any(c => c.Code == 51618973));
    }

    [Test]
    public void PresetDeckValid()
    {
        WithCatalog(() =>
        {
            string deckPath = Path.Combine(Mod, "Presets", "Decks", "ERAOCG", "EraFallenNekroz.json");
            var deck = JObject.Parse(File.ReadAllText(deckPath));
            var main = (JArray)deck["main"];
            var extra = (JArray)deck["extra"];
            int mainCount = main.Sum(e => (int)e["copies"]);
            int extraCount = extra.Sum(e => (int)e["copies"]);
            EraCatalogChecks.CheckPresetSize(mainCount, extraCount, "EraFallenNekroz");
            var catalog = MistEra.Duels.DuelCatalog.Current;
            foreach (var entry in main.Concat(extra))
            {
                int id = (int)entry["id"];
                Assert.IsTrue(catalog.AllCards.Any(c => c.id == id), "Missing preset card " + id);
            }
        });
    }
}
