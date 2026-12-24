using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using NUnit.Framework;

public class OcgClimaxMagicChecks
{
    static readonly string Root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
    static readonly string Mod = Path.Combine(Root, "Mods", "OcgScriptsEra");
    static readonly string OcgMod = Path.Combine(Root, "Mods", "OcgScripts");

    static void WithCatalog(Action check)
    {
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "Generic.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraGeneric.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraMindControl.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraClimaxMagic.json")));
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
EraGenderTable={[39860]=1,[39861]=1,[39862]=1,[39863]=1,[59832]=1,[59833]=1,[59834]=1,[59835]=1,[59836]=1,[59837]=2,[159837]=1,[14558127]=1,[46986414]=2,[9990]=2}
EraCardTable={[39860]=true,[39861]=true,[39862]=true,[39863]=true,[59832]=true,[59833]=true,[59834]=true,[59835]=true,[59836]=true,[59837]=true,[159837]=true,[79810]=true,[79811]=true,[79812]=true,[79813]=true,[79814]=true,[99630]=true,[99631]=true}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function m(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_MZONE,seq or 0,pos or POS_FACEUP_ATTACK,true) end
local function fz(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,5,POS_FACEUP,true) end
local function s(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,seq or 0,pos or POS_FACEDOWN,true) end
local function g(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_GRAVE,0,POS_FACEUP,true) end
local function d(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_DECK,0,POS_FACEDOWN) end
local function h(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_HAND,0,POS_FACEUP) end
local function ex(id,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_EXTRA,0,pos or POS_FACEDOWN) end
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
        Assert.GreaterOrEqual(i, 0, "SpSummon " + code);
        return p.SpSummon(i);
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
        const string name = "climax_magic_scenario.lua";
        var board = new OcgBoard();
        var received = new List<string>();
        WithCatalog(() =>
        {
            OcgLibrary.SetVirtualScript(name, Setup + setup + "\nDebug.ReloadFieldEnd()");
            try
            {
                using var duel = OcgDuel.Create(39860);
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
    public void CatalogAndPresetDeckValid()
    {
        EraCatalogChecks.CheckPresetSize(40, 12, "EraClimaxMagic");
        uint[] expected = {
            39860, 39861, 39862, 39863,
            59832, 59833, 59834, 59835, 59836, 59837, 159837,
            79810, 79811, 79812, 79813, 79814, 99630
        };
        foreach (uint id in expected)
            Assert.IsTrue(MistEra.Duels.DuelCatalog.Current.AllCards.Any(c => c.id == id), "Missing catalog card " + id);
    }

    [Test]
    public void GenniSearchAndEdelHaineQuickEffects()
    {
        var p = Play(@"
s(39860,0,0,POS_FACEUP)
d(79810,0)
m(39861,0,0)
g(79811,0)
", new[] { Activate(39860), Activate(39861) }, pick: 79810);
        Assert.AreEqual(7200, p[0].LP);
        Assert.IsTrue(p[0].Hand.Exists(c => c.Code == 79810));
        Assert.IsTrue(p[0].Hand.Exists(c => c.Code == 79811));
        Assert.IsTrue(p[0].SZone.Any(c => c != null && c.Code == 39861));
    }

    [Test]
    public void MarkaPlacesSelfAndActivatesLabFromDeck()
    {
        var p = Play(@"
h(39863,0)
d(79810,0)
d(14558127,0)
", new[] { (Func<OcgPrompt, OcgReply>)(pr =>
        {
            int i = pr.Activatable.FindIndex(a => a.Card.Code == 39863 && a.Description == (39863u << 4));
            Assert.GreaterOrEqual(i, 0, "Marka M1 activation");
            return pr.Activate(i);
        }) }, yes: false);
        Assert.IsTrue(p[0].SZone.Any(c => c != null && c.Code == 39863));
        Assert.IsNotNull(p[0].SZone[5]);
        Assert.AreEqual(79810u, p[0].SZone[5].Code);
    }

    [Test]
    public void LaboratoryAbsorbCounterAndSpecialSummonFromSZone()
    {
        var p = Play(@"
h(79810,0)
d(14558127,0)
s(39860,0,0,POS_FACEUP)
h(79811,0)
d(79812,0)
", new[] { Activate(79810), Activate(79811), Activate(79810) },
            picks: new uint[] { 14558127, 79812, 39860 }, yes: true);
        Assert.IsNotNull(p[0].SZone[5]);
        Assert.AreEqual(79810u, p[0].SZone[5].Code);
        Assert.IsTrue(p[0].Removed.Exists(c => c.Code == 14558127));
        Assert.IsTrue(p[0].MZone.Any(c => c != null && c.Code == 39860));
    }

    [Test]
    public void DimensionMagicConvertsOpponentAndHarvestsLP()
    {
        var p = Play(@"
h(79813,0)
h(79812,0)
m(14558127,0,1)
", new[] { Activate(79813), Activate(79812), Activate(79813) },
            picks: new uint[] { 14558127 }, optionIndex: 0);
        Assert.IsTrue(p[1].SZone.Any(c => c != null && c.Code == 14558127 && c.CurrentCode == 179813));
        Assert.Greater(p[0].LP, 8000);
    }

    [Test]
    public void ClimaxMagicFusionSummonsTriServantsAndKingYou()
    {
        var p = Play(@"
h(79814,0)
g(39860,0)
g(39861,0)
ex(59834,0)
", new[] { Activate(79814) }, yes: false);
        Assert.IsTrue(p[0].MZone.Any(c => c != null && c.Code == 59834));
    }

    [Test]
    public void VerreDrainAndTransformIntoSandrion()
    {
        var p = Play(@"
m(59833,0,0)
local lab=fz(79810,0)
lab:AddCounter(0x1,4)
ex(59835,0)
", new[] { Activate(59833) }, yes: true);
        // 8000 + 4*300 - 2000 = 7200
        Assert.AreEqual(7200, p[0].LP);
        Assert.IsTrue(p[0].MZone.Any(c => c != null && c.Code == 59835));
    }

    [Test]
    public void AruruEquipsFromOpponentDeck()
    {
        var p = Play(@"
ex(59836,0)
h(79811,0)
m(39860,0,0)
m(39861,1,0)
d(14558127,1)
", new[] { SpSummon(59836) }, trigger: 59836, picks: new uint[] { 79811, 14558127 });
        Assert.IsTrue(p[0].MZone.Any(c => c != null && c.Code == 59836));
        Assert.IsTrue(p[0].SZone.Any(c => c != null && c.Code == 14558127));
    }

    [Test]
    public void CannonHandActivationBurnAndGenderedRemoval()
    {
        var p = Play(@"
local lab=fz(79810,0)
lab:AddCounter(0x1,5)
h(99630,0)
m(14558127,0,1)
", new[] { Activate(99630) }, optionIndex: 1);
        Assert.AreEqual(7000, p[1].LP);
    }

    [Test]
    public void PresetDeckPlayoutCompletesCleanly()
    {
        WithCatalog(() =>
        {
            var presetPath = Path.Combine(Mod, "Presets", "Decks", "ERAOCG", "EraClimaxMagic.json");
            Assert.IsTrue(File.Exists(presetPath), presetPath);
            var json = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(presetPath));
            var main = new List<uint>();
            foreach (var e in json["main"])
                for (int i = 0; i < (int)e["copies"]; i++) main.Add((uint)e["id"]);
            var extra = new List<uint>();
            foreach (var e in json["extra"])
                for (int i = 0; i < (int)e["copies"]; i++) extra.Add((uint)e["id"]);
            Assert.AreEqual(40, main.Count);
            Assert.AreEqual(12, extra.Count);
            using var duel = OcgDuel.Create(59833);
            duel.SetPlayer(0, 8000, 5, 1);
            duel.SetPlayer(1, 8000, 5, 1);
            foreach (uint id in main) { duel.AddCard(id, 0, 0, OcgLocation.Deck, 0, OcgPosition.FaceDown); duel.AddCard(id, 1, 1, OcgLocation.Deck, 0, OcgPosition.FaceDown); }
            foreach (uint id in extra) { duel.AddCard(id, 0, 0, OcgLocation.Extra, 0, OcgPosition.FaceDown); duel.AddCard(id, 1, 1, OcgLocation.Extra, 0, OcgPosition.FaceDown); }
            duel.Start();
            var p = new OcgPrompt();
            for (int step = 0; step < 300 && !duel.Ended; step++)
            {
                duel.Process();
                for (int o = 0; o < duel.Length;)
                {
                    byte msg = duel.Buffer[o];
                    int len = OcgMsg.Length(duel.Buffer, o);
                    if (OcgPrompt.IsPrompt(msg))
                    {
                        p.Parse(duel.Buffer, o);
                        duel.Respond(OcgSimpleBot.Choose(p, 0, 0, null));
                    }
                    o += len;
                }
            }
        });
    }
}
