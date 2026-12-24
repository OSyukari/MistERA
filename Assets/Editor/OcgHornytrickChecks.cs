using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public class OcgHornytrickChecks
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
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraSlaveTokens.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraHornytrick.json")));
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
EraGenderTable={[59570]=1,[59571]=1,[59572]=1,[59573]=1,[59574]=1,[14558127]=1,[27491571]=1,[51196805]=2,[16279989]=2}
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

    static Func<OcgPrompt, OcgReply> SpSummon(uint code) => p =>
    {
        int i = p.SpSummonable.FindIndex(c => c.Code == code);
        Assert.GreaterOrEqual(i, 0, "Special Summon " + code);
        return p.SpSummon(i);
    };

    static OcgReply EndTurn(OcgPrompt p) => p.EndPhase();

    static OcgPlayerBoard[] Play(string setup, Func<OcgPrompt, OcgReply>[] commands,
        uint trigger = 0, uint[] triggers = null, uint pick = 0, uint[] picks = null, string[] notices = null, string verify = null,
        Action<OcgPrompt> final = null, bool yes = true, int optionIndex = 0)
    {
        const string name = "hornytrick_scenario.lua";
        var board = new OcgBoard();
        var received = new List<string>();
        WithCatalog(() =>
        {
            OcgLibrary.SetVirtualScript(name, Setup + setup + "\nDebug.ReloadFieldEnd()");
            try
            {
                using var duel = OcgDuel.Create(59570);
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
                                duel.Respond(p.Choose(optionIndex < p.Values.Count ? optionIndex : 0));
                            else if (p.Kind == OcgPromptKind.SelectCard && picks != null && pickIndex < picks.Length)
                            {
                                if (p.Min > 1 && pickIndex + p.Min <= picks.Length)
                                {
                                    var idxs = new List<int>();
                                    for (int k = 0; k < p.Min; k++)
                                    {
                                        int ix = p.Cards.FindIndex(c => c.Card.Code == picks[pickIndex + k]);
                                        if (ix >= 0 && !idxs.Contains(ix)) idxs.Add(ix);
                                    }
                                    if (idxs.Count == p.Min) { pickIndex += p.Min; duel.Respond(p.Select(idxs.ToArray())); }
                                    else duel.Respond(OcgSimpleBot.Choose(p, 0, 0, null));
                                }
                                else if (p.Min <= 1)
                                {
                                    uint want = picks[pickIndex];
                                    int idx = p.Cards.FindIndex(c => c.Card.Code == want);
                                    if (idx >= 0) { pickIndex++; duel.Respond(p.Select(new[] { idx })); }
                                    else duel.Respond(OcgSimpleBot.Choose(p, 0, 0, null));
                                }
                                else duel.Respond(OcgSimpleBot.Choose(p, 0, 0, null));
                            }
                            else if (p.Kind == OcgPromptKind.SelectCard && pick != 0 && p.Cards.Exists(c => c.Card.Code == pick))
                                duel.Respond(p.Select(new[] { p.Cards.FindIndex(c => c.Card.Code == pick) }));
                            else duel.Respond(OcgSimpleBot.Choose(p, 0, 0, null));
                        }
                        o += len;
                    }
                }
                Assert.Fail("Scenario did not reach final state");
            }
            finally { OcgLibrary.RemoveVirtualScript(name); }
        });
        return board.Players;
    }

    [Test]
    public void SocutebossRevealProtectRecycleAndEndPhasePranks()
    {
        // ① Reveal Ghostrick Witch (27491571) -> SS face-down Defense (optionIndex=1) + search Hornytrick Goodnight (79765).
        var b = Play("h(59570) h(27491571) d(79765)",
            new[] { Activate(59570) },
            picks: new uint[] { 27491571, 79765 },
            optionIndex: 1);
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 27491571 && c.Position == OcgPosition.FaceDownDefense),
            "Revealed Ghostrick monster should be Special Summoned in face-down Defense Position");
        Assert.IsTrue(b[0].Hand.Any(c => c.Code == 79765), "Should search Hornytrick Goodnight");

        // ① Reveal Ghostrick Trap (99670) -> Set & activatable same turn + search Ghostrick monster (98707192).
        var b2 = Play("h(59570) h(99670) d(98707192) m(14558127,0,1)",
            new[] { Activate(59570), Activate(99670) },
            picks: new uint[] { 99670, 98707192 });
        Assert.IsTrue(b2[0].Hand.Any(c => c.Code == 98707192), "Should search Ghostrick Mary");
        Assert.IsTrue(b2[1].MZone.Any(c => c?.Code == 14558127 && c.Position == OcgPosition.FaceDownDefense),
            "Set Trap should be activatable same turn and flip opponent monster face-down");

        // ③ GY recycle: shuffle self into Deck and recover banished Ghostrick card.
        var b3 = Play("g(59570) rm(79765)",
            new[] { Activate(59570) },
            pick: 79765);
        Assert.IsFalse(b3[0].Grave.Any(c => c.Code == 59570), "Socuteboss should shuffle into Deck");
        Assert.IsTrue(b3[0].Hand.Any(c => c.Code == 79765), "Banished Goodnight should return to hand");

        // ④ End Phase reaction while face-down: fires prank_f for Female (14558127) and prank_m for Male (51196805).
        Play("m(59570,0,0,POS_FACEDOWN_DEFENSE) m(14558127,0,1,POS_FACEDOWN_DEFENSE) m(51196805,1,1,POS_FACEDOWN_DEFENSE) d(98707192,1)",
            new Func<OcgPrompt, OcgReply>[] { EndTurn },
            notices: new[] { "duel:59570:prank_f", "duel:59570:prank_m" });
    }

    [Test]
    public void GoodnightRitualWitchSetRewriteAndGyRevive()
    {
        // Goodnight (79765) Ritual Summons Socuteboss (59570) from GY -> flips own monster and all opponent monsters face-down.
        var b = Play("h(79765) g(59570) h(27491571) m(14558127,0,1) m(51196805,1,1)",
            new[] { Activate(79765) },
            picks: new uint[] { 59570, 27491571 });
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 59570 && c.Position == OcgPosition.FaceDownDefense),
            "Socuteboss should be Ritual Summoned and flipped face-down");
        Assert.IsTrue(b[1].MZone.Where(c => c != null).All(c => c.Position == OcgPosition.FaceDownDefense),
            "All opponent monsters should be flipped face-down");

        // Goodnight (79765) ② in GY bounces face-down monster and self to hand.
        var bBounce = Play("g(79765) m(59570,0,0,POS_FACEDOWN_DEFENSE)",
            new[] { Activate(79765) },
            pick: 59570);
        Assert.IsTrue(bBounce[0].Hand.Any(c => c.Code == 79765) && bBounce[0].Hand.Any(c => c.Code == 59570));

        // Witch (59571) ① on Ritual Summon Sets Ghostrick S/T from Deck (98707192 absorbs 79765's own-monster flip so 59571 stays face-up).
        var bWitch = Play("h(79765) h(59571) h(27491571) m(98707192,0,0) d(99670) m(14558127,0,1)",
            new[] { Activate(79765) },
            trigger: 59571,
            picks: new uint[] { 59571, 98707192, 99670, 14558127 },
            yes: true);
        Assert.IsTrue(bWitch[0].SZone.Any(c => c?.Code == 99670), "Witch should Set Ghostlive from Deck");

        var bRevive = Play("g(59571) g(99670)",
            new[] { Activate(59571) },
            pick: 99670);
        Assert.IsTrue(bRevive[0].MZone.Any(c => c?.Code == 59571 && c.Position == OcgPosition.FaceDownDefense),
            "Witch should revive face-down from GY");
        Assert.IsFalse(bRevive[0].Grave.Any(c => c.Code == 99670), "Ghostlive should shuffle into Deck");

        // Witch (59571) ④ End Phase reaction fires prank_f and prank_m.
        Play("m(59571,0,0) m(14558127,0,1,POS_FACEDOWN_DEFENSE) m(51196805,1,1,POS_FACEDOWN_DEFENSE) d(98707192,1)",
            new Func<OcgPrompt, OcgReply>[] { EndTurn },
            notices: new[] { "duel:59571:prank_f", "duel:59571:prank_m" });
    }

    [Test]
    public void AngelMillOrGenerateEndPhaseXyzAndGyRevive()
    {
        // ① Angel (59572) Quick Effect generates random Hornytrick S/T in GY when Deck is empty + flips opponent monster face-down.
        var b = Play("m(59572,0,0) m(14558127,0,1)",
            new[] { Activate(59572) },
            pick: 14558127);
        Assert.IsTrue(b[0].Grave.Any(c => c.Code is 79765 or 99670 or 99671 or 99672),
            "Angel should generate a Hornytrick Spell/Trap in GY");
        Assert.IsTrue(b[1].MZone.Any(c => c?.Code == 14558127 && c.Position == OcgPosition.FaceDownDefense));

        // ② Angel (59572) End Phase while face-down overlays Ghostrick Angel of Mischief (53334641) + attaches extra materials per face-down monster.
        Play("m(59572,0,0,POS_FACEDOWN_DEFENSE) m(27491571,1,0,POS_FACEDOWN_DEFENSE) ex(53334641) d(98707192,1)",
            new Func<OcgPrompt, OcgReply>[] { EndTurn },
            trigger: 59572,
            pick: 53334641,
            verify: @"
local xyz=Duel.GetFieldGroup(0,LOCATION_MZONE,0):Filter(Card.IsCode,nil,53334641):GetFirst()
assert(xyz, 'Ghostrick Angel of Mischief should be Xyz Summoned')
assert(xyz:GetOverlayCount()==2, 'Expected 2 materials (59572 + 1 face-down monster), got '..xyz:GetOverlayCount())");

        // ③ Angel (59572) GY Sets opponent GY S/T to opponent's field and SS self face-down.
        var bGy = Play("g(59572) g(99670,1)",
            new[] { Activate(59572) },
            pick: 99670);
        Assert.IsTrue(bGy[1].SZone.Any(c => c?.Code == 99670), "Opponent GY Trap should be Set to opponent S/T zone");
        Assert.IsTrue(bGy[0].MZone.Any(c => c?.Code == 59572 && c.Position == OcgPosition.FaceDownDefense));

        // ④ Angel End Phase reaction fires prank_f and prank_m.
        Play("m(59572,0,0) m(14558127,0,1,POS_FACEDOWN_DEFENSE) m(51196805,1,1,POS_FACEDOWN_DEFENSE) d(98707192,1)",
            new Func<OcgPrompt, OcgReply>[] { EndTurn },
            notices: new[] { "duel:59572:prank_f", "duel:59572:prank_m" });
    }

    [Test]
    public void MaryAltLinkSummonEffectAndEndPhasePrank()
    {
        // Alt Link-1 using opponent's face-down monster + ① SS Ghostrick Xyz (Rank 2 <= 2 Set cards) with +1 Xyz material.
        Play("ex(59573) ex(32224143) m(14558127,0,1,POS_FACEDOWN_DEFENSE) s(99670,0,0) s(99671,1,0)",
            new[] { SpSummon(59573), Activate(59573) },
            picks: new uint[] { 14558127, 32224143 },
            verify: @"
local xyz=Duel.GetFieldGroup(0,LOCATION_MZONE,0):Filter(Card.IsCode,nil,32224143):GetFirst()
assert(xyz, 'Ghostrick Socuteboss should be Special Summoned from Extra Deck')
assert(xyz:GetOverlayCount()==1, 'Xyz Summoned by Mary should gain 1 Xyz Material')");

        // ③ Mary End Phase reaction fires solo prank.
        Play("m(59573,0,0) m(14558127,0,1,POS_FACEDOWN_DEFENSE) d(98707192,1)",
            new Func<OcgPrompt, OcgReply>[] { EndTurn },
            notices: new[] { "duel:59573:prank" });
    }

    [Test]
    public void YukiNekomusumeAltXyzFlipTwoGyTriggerAndPranks()
    {
        // Alt Xyz overlaying face-down Ghostrick Witch -> ① Quick Effect detach 1 to flip 2 face-up monsters face-down.
        var b = Play("ex(59574) m(27491571,0,0,POS_FACEDOWN_DEFENSE) m(14558127,0,1) m(51196805,1,1)",
            new[] { SpSummon(59574), Activate(59574) },
            picks: new uint[] { 14558127, 51196805 });
        Assert.IsTrue(b[0].MZone.Any(c => c?.Code == 59574), "Yuki-Nekomusume should be Xyz Summoned");
        Assert.IsTrue(b[1].MZone.Where(c => c != null).All(c => c.Position == OcgPosition.FaceDownDefense),
            "Both opponent monsters should be flipped face-down");

        // ③ End Phase reaction fires prank_f and prank_m.
        Play("m(59574,0,0) m(14558127,0,1,POS_FACEDOWN_DEFENSE) m(51196805,1,1,POS_FACEDOWN_DEFENSE) d(98707192,1)",
            new Func<OcgPrompt, OcgReply>[] { EndTurn },
            notices: new[] { "duel:59574:prank_f", "duel:59574:prank_m" });
    }

    [Test]
    public void TrapsLureDanceAndBantationWork()
    {
        // 99671 ① Opponent Special Summons from Deck then flips 1 face-up monster face-down.
        var b = Play("s(99671,0,0) d(14558127,1) d(14558127,1) d(98707192,0)",
            new Func<OcgPrompt, OcgReply>[] { EndTurn },
            trigger: 99671);
        Assert.IsTrue(b[1].MZone.Any(c => c?.Code == 14558127 && c.Position == OcgPosition.FaceDownDefense),
            "Lure Dance should force opponent to SS and flip face-down");

        // 99672 ① Negates opponent on-field monster effect and flips it face-down.
        var b2 = Play("s(99672,0,0) m(59572,0,1) d(98707192,0) d(98707192,1)",
            new Func<OcgPrompt, OcgReply>[] { EndTurn, Activate(59572) },
            trigger: 99672);
        Assert.IsTrue(b2[1].MZone.Any(c => c?.Code == 59572 && c.Position == OcgPosition.FaceDownDefense),
            "Ban-tation should negate and flip opponent monster face-down");
    }

    [Test]
    public void PresetDeckValid()
    {
        WithCatalog(() =>
        {
            string deckPath = Path.Combine(Mod, "Presets", "Decks", "ERAOCG", "EraHornytrick.json");
            var deck = JObject.Parse(File.ReadAllText(deckPath));
            var main = (JArray)deck["main"];
            var extra = (JArray)deck["extra"];
            int mainCount = main.Sum(e => (int)e["copies"]);
            int extraCount = extra.Sum(e => (int)e["copies"]);
            EraCatalogChecks.CheckPresetSize(mainCount, extraCount, "EraHornytrick");
            var catalog = MistEra.Duels.DuelCatalog.Current;
            foreach (var entry in main.Concat(extra))
            {
                int id = (int)entry["id"];
                Assert.IsTrue(catalog.AllCards.Any(c => c.id == id), "Missing preset card " + id);
            }
            int[] expected = { 59570, 59571, 59572, 59573, 59574, 79765, 99670, 99671, 99672 };
            foreach (int id in expected)
                Assert.IsTrue(catalog.AllCards.Any(c => c.id == id), "Missing EraHornytrick card " + id);
        });
    }
}
