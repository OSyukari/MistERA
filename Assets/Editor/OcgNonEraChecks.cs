using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public class OcgNonEraChecks
{
    static readonly string Root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
    static readonly string Mod = Path.Combine(Root, "Mods", "OcgScriptsEra");
    static readonly string OcgMod = Path.Combine(Root, "Mods", "OcgScripts");

    static void WithCatalog(Action check)
    {
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "Generic.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "OCGStaples.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "eraocg_archetypes.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_original", "EraOriginalBMG.json")));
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
EraGenderTable={[41230939]=0,[45078193]=1,[40418351]=0,[97127906]=2,[30741334]=2,[88754763]=2,[22011689]=0,[38761908]=0,[71315423]=0,[56043446]=0,[43730887]=0,[70124586]=0,[44265115]=0,[20021]=1,[120021]=1,[38033121]=1,[23623653]=1}
EraCardTable={}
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

    static OcgPlayerBoard[] Play(string setup, Func<OcgPrompt, OcgReply>[] commands,
        List<string> receivedOut = null, bool yes = true)
    {
        const string name = "non_era_scenario.lua";
        var board = new OcgBoard();
        var received = new List<string>();
        WithCatalog(() =>
        {
            OcgLibrary.SetVirtualScript(name, Setup + setup + "\nDebug.ReloadFieldEnd()\nif Era and Era.InstallMaterialEvents then Era.InstallMaterialEvents() end");
            try
            {
                using var duel = OcgDuel.Create(24070);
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
                                    board.Read(duel, true);
                                    receivedOut?.AddRange(received);
                                    return;
                                }
                                duel.Respond(commands[command++](p));
                            }
                            else if (p.Kind == OcgPromptKind.SelectChain)
                            {
                                int f = p.Activatable.FindIndex(a => a.Forced);
                                if (f >= 0) duel.Respond(p.Chain(f));
                                else duel.Respond(p.Pass());
                            }
                            else if (p.Kind == OcgPromptKind.EffectYesNo || p.Kind == OcgPromptKind.YesNo)
                                duel.Respond(yes ? p.Yes() : p.No());
                            else duel.Respond(OcgSimpleBot.Choose(p, 0, 0, new List<uint>()));
                        }
                        o += len;
                    }
                }
                board.Read(duel, true);
                receivedOut?.AddRange(received);
            }
            finally { OcgLibrary.RemoveVirtualScript(name); }
        });
        return board.Players;
    }

    [Test]
    public void EraNonEraEventsHaveCompleteLocalizationAndValidSquatCom()
    {
        string evPath = Path.Combine(Mod, "Events", "Sex", "EraDuel_nsfw", "EraNonEra_Events.json");
        string locPath = Path.Combine(Mod, "Events", "Sex", "EraDuel_nsfw", "EraNonEra_Events_loc.json");
        var evJson = JObject.Parse(File.ReadAllText(evPath));
        var locJson = JObject.Parse(File.ReadAllText(locPath));
        var list = (JArray)evJson["Events"]["list"];
        Assert.AreEqual(36, list.Count);
        var zh = (JObject)locJson["Dictionary"]["Entries"]["zh-cn"];
        var en = (JObject)locJson["Dictionary"]["Entries"]["en-us"];
        foreach (JObject ev in list)
        {
            foreach (JObject node in (JArray)ev["events"])
            {
                string line = (string)node["line"];
                if (!string.IsNullOrEmpty(line))
                {
                    Assert.IsTrue(zh.ContainsKey(line), "Missing zh-cn key " + line);
                    Assert.IsTrue(en.ContainsKey(line), "Missing en-us key " + line);
                }
            }
        }
        var comJson = JObject.Parse(File.ReadAllText(Path.Combine(Root, "Data", "COM_Defs", "COM_sex", "COM_EraDuel_nsfw.json")));
        var squat = comJson["COMs"]["list"].SingleOrDefault(c => (string)c["ID"] == "com_sex_eraduel_squat");
        Assert.IsNotNull(squat);
        Assert.AreEqual(29, (int)squat["action"]);
        Assert.AreEqual("", (string)squat["channels"]);
    }

    [Test]
    public void CyberdarkHornEndPhaseEquipTriggersNonEraEvent()
    {
        var notices = new List<string>();
        Play(@"
h(41230939,0)
g(45078193,0)
d(38033121,0); d(38033121,1)
",
            new Func<OcgPrompt, OcgReply>[] { Summon(41230939), p => p.EndPhase() },
            notices);
        Assert.IsTrue(notices.Contains("duel:24070:equip"),
            "Expected duel:24070:equip, got: " + string.Join(", ", notices));
    }

    [Test]
    public void AlienShocktrooperHiddenBattleCaptureTriggersCaptureAndEndPhase()
    {
        var notices = new List<string>();
        Play(@"
m(97127906,0,0,POS_FACEUP_ATTACK)
m(23623653,0,1,POS_FACEUP_ATTACK)
d(38033121,0); d(38033121,1)
",
            new Func<OcgPrompt, OcgReply>[]
            {
                p => p.BattlePhase(),
                p => p.Attack(0),
                p => p.Main2(),
                p => p.EndPhase()
            },
            notices);
        Assert.IsTrue(notices.Contains("duel:27100:capture"),
            "Expected duel:27100:capture, got: " + string.Join(", ", notices));
        Assert.IsTrue(notices.Any(n => n.StartsWith("duel:27100:ep_", StringComparison.Ordinal)),
            "Expected duel:27100:ep_*, got: " + string.Join(", ", notices));
    }

    [Test]
    public void CoachKingGiantrainerTriggersSquatOnMonstersAndBothDuelists()
    {
        var notices = new List<string>();
        Play(@"
ex(30741334,0)
m(40418351,0,0); m(40418351,1,0); m(40418351,2,0)
m(23623653,0,1)
d(38033121,0); d(38033121,1)
",
            new Func<OcgPrompt, OcgReply>[] { SpSummon(30741334), Activate(30741334) },
            notices);
        Assert.IsTrue(notices.Contains("duel:51652:squat_monster"));
        Assert.IsTrue(notices.Contains("duel:51652:squat_owner"));
        Assert.IsTrue(notices.Contains("duel:51652:squat_opponent"));
    }

    [Test]
    public void GrowingBmgMaximumSummonAndEndPhaseExposeWithoutRobe()
    {
        var players = Play(@"
h(20021,0); h(38033121,0); h(38033121,0)
d(38033121,0); d(38033121,1)
",
            new Func<OcgPrompt, OcgReply>[] { Activate(20021) });
        var mz = players[0].MZone;
        Assert.IsTrue(mz.Any(c => c != null && c.Code == 120021), "Expected 120021 Core");
        Assert.IsTrue(mz.Any(c => c != null && c.Code == 120022), "Expected 120022 Rod");
        Assert.IsTrue(mz.Any(c => c != null && c.Code == 120023), "Expected 120023 Robe");

        var notices2 = new List<string>();
        Play(@"
m(120021,0,0)
d(38033121,0); d(38033121,1)
",
            new Func<OcgPrompt, OcgReply>[] { p => p.EndPhase() },
            notices2);
        Assert.IsTrue(notices2.Contains("duel:120021:endPhase_expose"),
            "Expected duel:120021:endPhase_expose, got: " + string.Join(", ", notices2));
    }

    [Test]
    public void GangielCounterAndByserShockAttackTriggerNonEraEvents()
    {
        var gNotices = new List<string>();
        Play(@"
m(51192573,0,0)
m(23623653,0,1)
d(38033121,0); d(38033121,1)
",
            new Func<OcgPrompt, OcgReply>[] { Activate(51192573) },
            gNotices);
        Assert.IsTrue(gNotices.Contains("duel:27106:counter"),
            "Expected duel:27106:counter, got: " + string.Join(", ", gNotices));

        var bNotices = new List<string>();
        Play(@"
m(17597059,0,0,POS_FACEUP_ATTACK)
m(23623653,0,1,POS_FACEUP_ATTACK)
d(38033121,0); d(38033121,1)
",
            new Func<OcgPrompt, OcgReply>[] { p => p.BattlePhase(), p => p.Attack(0) },
            bNotices);
        Assert.IsTrue(bNotices.Contains("duel:28061:torture_monster"),
            "Expected duel:28061:torture_monster, got: " + string.Join(", ", bNotices));
    }
}
