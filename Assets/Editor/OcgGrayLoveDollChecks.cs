using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public class OcgGrayLoveDollChecks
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
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "TournamentPool.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "eraocg_archetypes.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraGeneric.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraCrossSupport.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraGrayLoveDoll.json")));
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
EraGenderTable={[8006]=1,[8007]=1,[55551]=1,[55552]=1,[9990]=1,[14558127]=1,[59438930]=1,[84815190]=1,[73580471]=1,[44508094]=1}
EraDuelistCode={[0]=9990,[1]=9990}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function m(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_MZONE,seq or 0,pos or POS_FACEUP_ATTACK,true) end
local function s(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,seq or 0,pos or POS_FACEDOWN,true) end
local function g(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_GRAVE,0,POS_FACEUP,true) end
local function d(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_DECK,0,POS_FACEDOWN) end
local function h(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_HAND,0,POS_FACEUP) end
local function ex(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_EXTRA,0,POS_FACEDOWN) end
local function rm(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_REMOVED,0,POS_FACEUP) end
";

    static Func<OcgPrompt, OcgReply> Activate(uint code) => p =>
    {
        int i = p.Activatable.FindIndex(a => a.Card.Code == code);
        Assert.GreaterOrEqual(i, 0, "Activation " + code);
        return p.Activate(i);
    };

    static Func<OcgPrompt, OcgReply> Summon(uint code) => p =>
    {
        int i = p.Summonable.FindIndex(c => c.Code == code);
        Assert.GreaterOrEqual(i, 0, "Normal Summon " + code);
        return p.Summon(i);
    };

    static Func<OcgPrompt, OcgReply> SpSummon(uint code) => p =>
    {
        int i = p.SpSummonable.FindIndex(c => c.Code == code);
        Assert.GreaterOrEqual(i, 0, "Special Summon " + code);
        return p.SpSummon(i);
    };

    static OcgReply EndTurn(OcgPrompt p) => p.EndPhase();

    static OcgPlayerBoard[] Play(string setup, Func<OcgPrompt, OcgReply>[] commands,
        uint trigger = 0, uint[] triggers = null, uint pick = 0, uint[] picks = null, string[] notices = null, string verify = null,
        Action<OcgPrompt> final = null, bool yes = true, int announceNumber = 7)
    {
        const string name = "gray_love_doll_scenario.lua";
        var board = new OcgBoard();
        var received = new List<string>();
        WithCatalog(() =>
        {
            OcgLibrary.SetVirtualScript(name, Setup + setup + "\nDebug.ReloadFieldEnd()");
            try
            {
                using var duel = OcgDuel.Create(8006);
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
                            else if (p.Kind == OcgPromptKind.AnnounceNumber)
                            {
                                int idx = p.Values.IndexOf((uint)announceNumber);
                                duel.Respond(p.Choose(idx >= 0 ? idx : 0));
                            }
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
    public void LiquiaHandEffectGeneratesDuelistAndSummonsFemaleToOpponent()
    {
        // Liquia (8006) reveals self, sends self + Graydle Cobra to GY, destroys Graydle Eagle from Deck,
        // generates Duelist (9990) in hand (emits gen_master), then SS Ash Blossom (14558127) to opp field (emits caress_target) and negates it.
        var b = Play("h(8006) h(93445074) d(29834183) d(14558127)",
            new[] { Activate(8006) },
            picks: new uint[] { 93445074, 29834183, 14558127 },
            notices: new[] { "duel:8006:gen_master", "duel:8006:caress_target" },
            verify: @"
local ash=Duel.GetFieldCard(1,LOCATION_MZONE,0)
assert(ash and ash:IsCode(14558127), 'Ash not summoned to opp field')
assert(ash:IsDisabled(), 'Ash effects should be negated this turn')");
        Assert.IsTrue(b[0].Hand.Any(c => c.Code == 9990), "Duelist (9990) should be generated in hand");
        Assert.IsTrue(b[0].Grave.Any(c => c.Code == 29834183), "Graydle Eagle should be destroyed to GY");
    }

    [Test]
    public void LiquiaLevelChangeOnSummon()
    {
        // Normal Summon Liquia (via Tribute of Graydle Eagle? Use Special Summon via Lurebelle or direct m + test level change on summon).
        // Use Gray Love Doll Slime Egg (31056) in hand + Liquia (8006) in hand: reveal 31056, shuffle 8006, SS 8006 from Deck -> 8006 ② changes Level to 7.
        var b = Play("h(31056) h(8006)",
            new[] { Activate(31056) },
            trigger: 8006,
            picks: new uint[] { 8006, 8006 },
            announceNumber: 7,
            verify: @"
local liq=Duel.GetFieldCard(0,LOCATION_MZONE,0)
assert(liq and liq:IsCode(8006), 'Liquia not on field')
assert(liq:GetLevel()==7, 'Expected Level 7, got '..liq:GetLevel())");
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 8006));
    }

    [Test]
    public void LurebelleInherentSummonEggSearchAndDestroySteal()
    {
        // With Ash Blossom on opponent's field, Lurebelle (8007) inherently SS from hand, searches Slime Egg (31056) emitting duel:8007:egg.
        var b = Play("h(8007) d(31056) m(14558127,0,1)",
            new[] { SpSummon(8007) },
            trigger: 8007,
            pick: 31056,
            notices: new[] { "duel:8007:egg" });
        Assert.IsTrue(b[0].Hand.Any(c => c.Code == 31056), "Slime Egg should be added to hand");
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 8007));

        // When Lurebellestar (55551) destroys Lurebelle (8007) from Deck, Lurebelle ③ equips to opp Ash Blossom, takes control (duel:8007:caress_target), and SS Graydle Eagle from GY.
        var b2 = Play("m(55551,0,0) d(8007) g(29834183) m(14558127,0,1)",
            new[] { Activate(55551) },
            trigger: 8007,
            picks: new uint[] { 8007, 14558127, 29834183 },
            notices: new[] { "duel:8007:caress_target" });
        Assert.IsTrue(b2[0].MZone.Any(c => c?.Code == 14558127), "Ash Blossom control should be taken");
        Assert.IsTrue(b2[0].MZone.Any(c => c?.Code == 29834183), "Graydle Eagle should be revived from GY");
        Assert.IsTrue(b2[0].SZone.Any(c => c?.Code == 8007), "Lurebelle should be equipped in SZone");
    }

    [Test]
    public void LurebellestarDestroyStealEquipAndGyRecycle()
    {
        // Lurebellestar (55551) destroys itself with ① -> triggers ②: SS Ash Blossom from Deck as Graydle (negated) + equips self (+1000 ATK, duel:55551:caress_target).
        var b = Play("m(55551,0,0) d(14558127)",
            new[] { Activate(55551) },
            trigger: 55551,
            picks: new uint[] { 55551, 14558127, 14558127 },
            notices: new[] { "duel:55551:caress_target" },
            verify: @"
local ash=Duel.GetFieldCard(0,LOCATION_MZONE,0)
assert(ash and ash:IsCode(14558127), 'Ash not summoned')
assert(ash:IsSetCard(SET_GRAYDLE), 'Ash should be treated as Graydle')
assert(ash:IsDisabled(), 'Ash effects should be negated this turn')
assert(ash:GetAttack()==1000, 'Ash should have +1000 ATK from equip, got '..ash:GetAttack())");
        Assert.IsTrue(b[0].SZone.Any(c => c?.Code == 55551));

        // Lurebellestar (55551) ③ in GY returns to Extra Deck, draws 1 (non-Graydle 24224830), and shuffles 3 Graydle cards from GY/banished into Deck.
        var b2 = Play("g(55551) g(29834183) g(66451379) rm(93445074) d(24224830)",
            new[] { Activate(55551) });
        Assert.IsTrue(b2[0].Extra.Any(c => c.Code == 55551), "55551 should return to Extra Deck");
        Assert.IsTrue(b2[0].Hand.Any(c => c.Code == 24224830), "Should draw 1 card");
        Assert.IsFalse(b2[0].Grave.Any(c => c.Code == 29834183 || c.Code == 66451379), "GY Graydle cards should be shuffled into Deck");
        Assert.IsFalse(b2[0].Removed.Any(c => c.Code == 93445074), "Banished Graydle card should be shuffled into Deck");
    }

    [Test]
    public void LiquiabelleSynchroSearchNegateBarrierAndGyRevive()
    {
        // Synchro Summon Liquiabelle (55552, Lv10) using Lurebelle (Lv3 Graydle Tuner) + Liquia (Lv5) + Slime Egg (Lv2) -> ① adds banished 31056 (duel:55552:egg).
        var b = Play("m(8007,0,0) m(8006,1,0) m(31056,2,0) ex(55552) rm(31056)",
            new[] { SpSummon(55552) },
            trigger: 55552,
            pick: 31056,
            notices: new[] { "duel:55552:egg" });
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 55552), "Liquiabelle should be Synchro Summoned");
        Assert.IsTrue(b[0].Hand.Any(c => c.Code == 31056), "Banished Slime Egg should be added to hand");

        // Liquiabelle (55552) ③ in GY destroys own Female monster (Ash Blossom) to SS self ignoring Summoning conditions.
        var b2 = Play("g(55552) m(14558127,0,0)",
            new[] { Activate(55552) },
            pick: 14558127);
        Assert.IsTrue(b2[0].MZone.Any(c => c?.Code == 55552), "Liquiabelle should revive from GY");
        Assert.IsTrue(b2[0].Grave.Any(c => c.Code == 14558127), "Ash Blossom should be destroyed");
    }

    [Test]
    public void LiquiabelleNegatesOpponentEffectWithBarrier()
    {
        // Opponent activates Graydle Impact (2759860) on Turn 2; p0 chains Liquiabelle (55552) ② destroying Graydle Eagle from Deck -> emits duel:55552:negate_barrier and negates activation.
        var b = Play("m(55552,0,0) d(29834183) h(2759860,1) d(8007,1) d(29834183,0)",
            new Func<OcgPrompt, OcgReply>[] { EndTurn, Activate(2759860) },
            trigger: 55552,
            pick: 29834183,
            notices: new[] { "duel:55552:negate_barrier" });
        Assert.IsTrue(b[0].Grave.Any(c => c.Code == 29834183), "Graydle Eagle should be destroyed to GY");
        Assert.IsFalse(b[1].SZone.Any(c => c?.Code == 2759860), "Negated Graydle Impact should not remain on field");
    }

    [Test]
    public void PresetDeckValid()
    {
        WithCatalog(() =>
        {
            string deckPath = Path.Combine(Mod, "Presets", "Decks", "ERAOCG", "EraGrayLoveDoll.json");
            var deck = JObject.Parse(File.ReadAllText(deckPath));
            var main = (JArray)deck["main"];
            var extra = (JArray)deck["extra"];
            int mainCount = main.Sum(e => (int)e["copies"]);
            int extraCount = extra.Sum(e => (int)e["copies"]);
            EraCatalogChecks.CheckPresetSize(mainCount, extraCount, "EraGrayLoveDoll");
            var catalog = MistEra.Duels.DuelCatalog.Current;
            foreach (var entry in main.Concat(extra))
            {
                int id = (int)entry["id"];
                Assert.IsTrue(catalog.AllCards.Any(c => c.id == id), "Missing preset card " + id);
            }
            Assert.IsTrue(catalog.AllCards.Any(c => c.id == 8006), "Missing 8006");
            Assert.IsTrue(catalog.AllCards.Any(c => c.id == 8007), "Missing 8007");
            Assert.IsTrue(catalog.AllCards.Any(c => c.id == 55551), "Missing 55551");
            Assert.IsTrue(catalog.AllCards.Any(c => c.id == 55552), "Missing 55552");
        });
    }
}
