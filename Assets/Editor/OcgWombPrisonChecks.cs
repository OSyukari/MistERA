using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using MistEra.Duels;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public class OcgWombPrisonChecks
{
    static readonly string Root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
    static readonly string Mod = Path.Combine(Root, "Mods", "OcgScriptsEra");
    static readonly string OcgMod = Path.Combine(Root, "Mods", "OcgScripts");

    static void WithCatalog(Action check)
    {
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "Generic.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "Staples.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "TournamentPool.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraGeneric.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraWombPrison.json")));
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
EraGenderTable={[59451]=1,[59456]=1,[14558127]=1,[39870]=1,[39871]=1,[39872]=1}
EraDuelistCode={[0]=14558127,[1]=14558127}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function m(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_MZONE,seq or 0,pos or POS_FACEUP_ATTACK,true) end
local function s(id,seq,p,pos) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,seq or 0,pos or POS_FACEDOWN,true) end
local function g(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_GRAVE,0,POS_FACEUP,true) end
local function rm(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_REMOVED,0,POS_FACEUP,true) end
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

    static Func<OcgPrompt, OcgReply> Summon(uint code) => p =>
    {
        int i = p.Summonable.FindIndex(c => c.Code == code);
        Assert.GreaterOrEqual(i, 0, "Summon " + code);
        return p.Summon(i);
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

    static OcgReply End(OcgPrompt p) => p.EndPhase();

    static OcgPlayerBoard[] Play(string setup, Func<OcgPrompt, OcgReply>[] commands,
        List<string> notices = null, uint pick = 0, bool yes = true, int optionIndex = 0)
    {
        const string name = "wombprison_scenario.lua";
        var board = new OcgBoard();
        var received = notices ?? new List<string>();
        WithCatalog(() =>
        {
            OcgLibrary.SetVirtualScript(name, Setup + setup + "\nDebug.ReloadFieldEnd()");
            try
            {
                using var duel = OcgDuel.Create(59450);
                Assert.IsTrue(duel.LoadScript(name), setup);
                duel.Start();
                var p = new OcgPrompt();
                var values = new List<int>();
                int command = 0;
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
                                received.Add(key);
                        }
                        else if (OcgPrompt.IsPrompt(msg))
                        {
                            p.Parse(duel.Buffer, o);
                            if (p.Kind == OcgPromptKind.IdleCommand || p.Kind == OcgPromptKind.BattleCommand)
                            {
                                if (command < commands.Length)
                                {
                                    duel.Respond(commands[command++](p));
                                }
                                else
                                {
                                    board.Read(duel, true);
                                    return;
                                }
                            }
                            else if (p.Kind == OcgPromptKind.SelectChain)
                            {
                                int f = p.Activatable.FindIndex(a => a.Forced);
                                if (f >= 0) duel.Respond(p.Chain(f));
                                else if (p.Activatable.Count > 0 && command > 0 && yes) duel.Respond(p.Chain(0));
                                else duel.Respond(p.Pass());
                            }
                            else if (p.Kind == OcgPromptKind.YesNo || p.Kind == OcgPromptKind.EffectYesNo)
                                duel.Respond(yes ? p.Yes() : p.No());
                            else if (p.Kind == OcgPromptKind.Option)
                                duel.Respond(p.Choose(Math.Min(optionIndex, Math.Max(0, p.Values.Count - 1))));
                            else if (p.Kind == OcgPromptKind.SelectPosition)
                                duel.Respond(p.Position(OcgPosition.FaceUpAttack));
                            else if (p.Kind == OcgPromptKind.SelectCard || p.Kind == OcgPromptKind.SelectTribute || p.Kind == OcgPromptKind.SelectSum || p.Kind == OcgPromptKind.SelectUnselect)
                                duel.Respond(SelectCards(p, pick));
                            else
                                duel.Respond(OcgSimpleBot.Choose(p, 0, 0, null));
                        }
                        o += len;
                    }
                }
            }
            finally
            {
                OcgLibrary.RemoveVirtualScript(name);
            }
        });
        return board.Players;
    }

    static OcgReply SelectCards(OcgPrompt p, uint pick)
    {
        var chosen = new List<int>();
        if (pick != 0)
        {
            for (int i = 0; i < p.Cards.Count && chosen.Count < p.Min; i++)
                if (p.Cards[i].Card.Code == pick) chosen.Add(i);
        }
        for (int i = 0; i < p.Cards.Count && chosen.Count < p.Min; i++)
            if (!chosen.Contains(i)) chosen.Add(i);
        return p.Select(chosen.ToArray());
    }

    [Test]
    public void CatalogAndPresetRegistered()
    {
        var catalog = DuelCatalog.Current;
        int[] ids = { 59450, 59451, 59452, 59453, 59454, 59455, 59456, 79450, 79451, 99450, 99451, 99452, 159450, 159451, 159452, 179450 };
        foreach (int id in ids)
            Assert.IsTrue(catalog.AllCards.Any(c => c.id == id), "Missing catalog card " + id);
        EraCatalogChecks.CheckPresetSize(40, 9, "EraWombPrison");
    }

    [Test]
    public void SpawnKantaiOneReturnsAndSummonsNewbornAberration()
    {
        var notices = new List<string>();
        var players = Play(@"
h(59450)
m(14558127, 0)
d(79450)
d(59450)
d(59450)
d(14558127, 1)
d(14558127, 1)
", new[]
        {
            Summon(59450),
            Activate(59450),
            End,
            End,
            End
        }, notices, pick: 14558127);

        Assert.IsTrue(notices.Contains("duel:59450:kantai_start"), string.Join(", ", notices));
        Assert.IsTrue(notices.Contains("duel:59450:kantai_complete"), string.Join(", ", notices));
        Assert.IsTrue(notices.Contains("duel:59450:kantai_birth"), string.Join(", ", notices));
        Assert.IsTrue(players[0].MZone.Any(c => c != null && c.Code == 14558127), "Female monster should return");
        Assert.IsTrue(players[0].MZone.Any(c => c != null && c.Code == 159450), "Newborn Aberration token should be summoned");
    }

    [Test]
    public void PrincessGuestTokenTicksAndCompletes()
    {
        var notices = new List<string>();
        var players = Play(@"
h(59451)
d(59450)
d(59450)
d(59450)
d(59450)
d(14558127, 1)
d(14558127, 1)
d(14558127, 1)
", new[]
        {
            Activate(59451),
            End,
            End,
            End,
            End,
            End
        }, notices);

        Assert.IsTrue(notices.Contains("duel:59451:kiss_player"), string.Join(", ", notices));
        Assert.IsTrue(notices.Contains("duel:179450:player_start"), string.Join(", ", notices));
        Assert.IsTrue(notices.Contains("duel:179450:player_tick"), string.Join(", ", notices));
        Assert.IsTrue(notices.Contains("duel:179450:player_complete"), string.Join(", ", notices));
        Assert.IsTrue(notices.Contains("duel:179450:player_birth"), string.Join(", ", notices));
        Assert.AreEqual(6000, players[0].LP, "Two Standby Phase ticks should deal 2000 total damage");
        Assert.IsTrue(players[0].MZone.Any(c => c != null && c.Code == 159451), "Weaned Aberration should be summoned");
        Assert.IsFalse(players[0].SZone.Any(c => c != null && c.Code == 179450), "Guest token should vanish after completion");
    }

    [Test]
    public void GatekeeperAtkBoostAndFarewellEmergencyReturn()
    {
        var notices = new List<string>();
        var players = Play(@"
h(59452)
h(79451)
m(14558127, 0)
m(14558127, 1)
d(59450)
d(14558127, 1)
", new[]
        {
            Activate(59452),
            Activate(79451),
            End
        }, notices);

        Assert.IsTrue(notices.Contains("duel:59450:kantai_start"), string.Join(", ", notices));
        Assert.IsTrue(notices.Contains("duel:59450:kantai_emergency"), string.Join(", ", notices));
        var gk = players[0].MZone.FirstOrDefault(c => c != null && c.Code == 59452);
        Assert.IsNotNull(gk, "Gatekeeper should be on field");
        Assert.AreEqual(2600, gk.Attack, "With 1 remaining non-theme Kantai monster, Gatekeeper should have 2000 + 600 ATK");
    }

    [Test]
    public void BroodbeastAndMotherLinkAgeInheritance()
    {
        var players = Play(@"
m(159452, 0)
ex(59453)
m(14558127, 0, 1)
d(59450)
d(14558127, 1)
", new[]
        {
            SpSummon(59453),
            Activate(59453),
            End
        });

        var bb = players[0].MZone.FirstOrDefault(c => c != null && c.Code == 59453);
        Assert.IsNotNull(bb, "Broodbeast should be Link Summoned using Fledgling Aberration");
        Assert.AreEqual(2900, bb.Attack, "Level 6 material should grant +900 ATK (2000 -> 2900)");
    }

    [Test]
    public void WardenStackXyzAndLullabyAura()
    {
        var players = Play(@"
m(59450, 0)
m(14558127, 1)
ex(59454)
s(99451, 0, 0, POS_FACEUP)
d(79450)
g(79451)
m(14558127, 0, 1)
d(14558127, 1)
", new[]
        {
            SpSummon(59454),
            End
        });

        var warden = players[0].MZone.FirstOrDefault(c => c != null && c.Code == 59454);
        Assert.IsNotNull(warden, "Warden should be stacked Xyz Summoned onto Spawn");
        Assert.IsTrue(players[0].Hand.Any(c => c.Code == 79450), "Warden ① should search WombPrison Spell/Trap");
    }

    [Test]
    public void EventsSchemaAndZeroKanaInZhCn()
    {
        var evPath = Path.Combine(Mod, "Events", "Sex", "EraDuel_nsfw", "EraWombPrison_Events.json");
        var locPath = Path.Combine(Mod, "Events", "Sex", "EraDuel_nsfw", "EraWombPrison_Events_loc.json");
        var evJson = JObject.Parse(File.ReadAllText(evPath));
        var list = (JArray)evJson["Events"]?["list"];
        Assert.IsNotNull(list, "Events.list missing");
        Assert.AreEqual(16, list.Count);
        foreach (JObject ev in list)
        {
            Assert.IsFalse(string.IsNullOrWhiteSpace((string)ev["_comment"]), "Missing _comment on " + ev["ID"]);
            var entries = (JArray)ev["events"];
            Assert.AreEqual("start", (string)entries[0]["label"], "First entry must be 'start' on " + ev["ID"]);
        }

        var locJson = JObject.Parse(File.ReadAllText(locPath));
        var zh = (JObject)locJson["Dictionary"]?["Entries"]?["zh-cn"];
        var en = (JObject)locJson["Dictionary"]?["Entries"]?["en-us"];
        Assert.IsNotNull(zh);
        Assert.IsNotNull(en);
        Assert.AreEqual(zh.Count, en.Count, "zh-cn and en-us entry count mismatch");
        var kana = new Regex(@"[\u3040-\u309F\u30A0-\u30FF]");
        foreach (var prop in zh.Properties())
            Assert.IsFalse(kana.IsMatch((string)prop.Value ?? ""), "Kana found in zh-cn key " + prop.Name);
    }
}
