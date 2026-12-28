using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public static class OcgSealedToysChecks
{
    const string Setup = @"
EraGenderTable={[39607]=1,[39608]=2,[39609]=2}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local function m(id,i,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_MZONE,i or 0,POS_FACEUP_ATTACK,true) end
local function h(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_HAND,0,POS_FACEUP) end
local function g(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_GRAVE,0,POS_FACEUP,true) end
local function x(id) return Debug.AddCard(id,0,0,LOCATION_EXTRA,0,POS_FACEDOWN) end
local function d(id,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_DECK,0,POS_FACEDOWN) end
local function st(id,i,p) return Debug.AddCard(id,p or 0,p or 0,LOCATION_SZONE,i or 0,POS_FACEUP,true) end
";
    internal static string Init()
    {
        string root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        OcgLibrary.InitializeDefault(Path.Combine(root, "Data"));
        string mod = Path.Combine(root, "Mods", "OcgScriptsEra");
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(mod, "Cards", "ERAOCG_nsfw", "EraSealedToys.json")));
        foreach (string module in new[] { "EraSugarRush", "EraSlaveTokens" })
            OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(mod, "Cards", "ERAOCG_nsfw", module + ".json")));
        return mod;
    }

    internal static OcgPlayerBoard[] Play(string setup, uint action, uint trigger = 0, bool monster = false,
        bool end = false, string notice = null, int target = 0, int intensity = 0, string verify = null, int win = 0)
    {
        Init();
        string script = "toy_sugar_" + action + ".lua";
        var errors = new List<string>();
        var args = new List<int>();
        int matches = 0;
        void Capture(IntPtr handle, string text) => errors.Add(text);
        OcgLibrary.ScriptError += Capture;
        OcgLibrary.SetVirtualScript(script, Setup + setup + "\nDebug.ReloadFieldEnd()");
        try
        {
            using var duel = OcgDuel.Create(490 + action);
            Assert.IsTrue(duel.LoadScript(script), string.Join("\n", errors));
            duel.Start();
            var p = new OcgPrompt();
            bool done = action == 0;
            for (int n = 0; n < 300 && !duel.Ended; n++)
            {
                duel.Process();
                Assert.IsEmpty(errors, setup + "\n" + string.Join("\n", errors));
                for (int i = 0; i < duel.Length;)
                {
                    int len = OcgMsg.Length(duel.Buffer, i);
                    Assert.Greater(len, 0);
                    if (duel.Buffer[i] == OcgMsg.Win)
                    {
                        Assert.AreEqual(0,duel.Buffer[i+1]);
                        Assert.AreEqual(win,duel.Buffer[i+2]);
                        return null;
                    }
                    if (duel.Buffer[i] == OcgMsg.StageNotify)
                    {
                        string key = OcgStage.ReadNotify(duel.Buffer, i, out _, args);
                        if (key.StartsWith("duel:"))
                        {
                            EraEventChecks.AssertDuelNotifyMatchesComPolarity(key, args[0], args.Count > 4 ? args[4] : 0);
                            if (key == notice)
                            {
                                matches++;
                                Assert.AreEqual(target == 0 ? 0 : 1, args[2]);
                                if (target != 0) Assert.AreEqual(target, args[4], "selected body");
                                Assert.AreEqual(intensity, args[1]);
                            }
                        }
                    }
                    else if (OcgPrompt.IsPrompt(duel.Buffer[i]))
                    {
                        p.Parse(duel.Buffer, i);
                        if (p.Kind == OcgPromptKind.IdleCommand)
                        {
                            if (done)
                            {
                                Assert.AreEqual(0, win, "Expected an alternate victory");
                                if (verify != null)
                                {
                                    OcgLibrary.SetVirtualScript(script, verify);
                                    Assert.IsTrue(duel.LoadScript(script), string.Join("\n", errors));
                                }
                                var board = new OcgBoard();
                                board.Read(duel, true);
                                Assert.IsEmpty(errors, string.Join("\n", errors));
                                if (notice != null) Assert.AreEqual(1, matches, notice);
                                return board.Players;
                            }
                            if (end) duel.Respond(p.EndPhase());
                            else
                            {
                                int k = p.Activatable.FindIndex(a => a.Card.Code == action);
                                Assert.GreaterOrEqual(k, 0, setup + " action " + action);
                                duel.Respond(p.Activate(k));
                            }
                            done = true;
                        }
                        else if (p.Kind == OcgPromptKind.SelectChain && done && trigger != 0 &&
                                 p.Activatable.Exists(a => a.Card.Code == trigger))
                            duel.Respond(p.Chain(p.Activatable.FindIndex(a => a.Card.Code == trigger)));
                        else if (p.Kind == OcgPromptKind.EffectYesNo && p.Card.Code != trigger)
                            duel.Respond(p.No());
                        else if (p.Kind == OcgPromptKind.Option) duel.Respond(p.Choose(monster ? 1 : 0));
                        else if (p.Kind == OcgPromptKind.YesNo) duel.Respond(p.Yes());
                        else duel.Respond(OcgSimpleBot.Choose(p, 0, 0, null));
                    }
                    i += len;
                }
            }
            Assert.Fail("No final idle command for " + setup);
            return null;
        }
        finally
        {
            OcgLibrary.RemoveVirtualScript(script);
            OcgLibrary.ScriptError -= Capture;
        }
    }

    [Test] public static void QueenDeploysFromHand()
    {
        var p = Play("st(79640) h(39607)",39607);
        Assert.IsTrue(p[0].MZone.Any(c => c?.Code == 39607));
    }

    [Test] public static void FitterPlacesFromDeck()
    {
        var p = Play("h(39608) d(79641)",39608,notice:"duel:79641:milker",intensity:1);
        Assert.IsTrue(p[0].SZone.Any(c => c?.Code == 79641));
        Assert.AreEqual(39608u,p[0].Grave.Single().Code);
    }

    [Test] public static void TrainerAnimatesAndSearches()
    {
        var p = Play("m(39609) st(79644) d(39608)",39609);
        Assert.AreEqual(600,p[0].MZone[0].Attack);
        Assert.IsTrue(p[0].MZone.Any(c => c?.Code == 79644 && c.Attack == 0));
        Assert.AreEqual(39608u,p[0].Hand.Single().Code);
    }

    [Test] public static void MilkerCountsDistinctEquips()
    {
        var p = Play("m(39609) m(59680,0,1) st(79641) st(79643,1) st(79643,2)",0);
        Assert.AreEqual(1800,p[0].MZone[0].Defense);
        Assert.AreEqual(600,p[1].MZone[0].Attack);
        Assert.AreEqual(1200,p[1].MZone[0].Defense);
    }

    [Test] public static void FiveDistinctNamesEnableVictory()
    {
        Play("st(79640) st(79641,1) st(79642,2) st(79643,3) st(79644,4)",79640,win:0x41);
    }

    static OcgDuelHost DarkToyDuel(int firstSeat = 1)
    {
        Init();
        uint[] toys = { 79640, 79641, 79642, 79643, 79644 };
        var host = new OcgDuelHost(79640, new[] { toys, toys },
            new[] { Array.Empty<uint>(), Array.Empty<uint>() }, firstSeat, false, false, dark:true);
        host.Advance();
        return host;
    }

    static void EquipAllFive(OcgDuelHost host)
    {
        for (int i = 0; i < 60 && host.AwaitingHuman; i++)
        {
            var p = host.Prompt;
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int index = p.Activatable.FindIndex(a => a.Card.Location == OcgLocation.Hand);
                if (index < 0)
                {
                    Assert.AreEqual(5, host.Board.Players[p.Player].SZone.Count(c => c != null));
                    return;
                }
                host.Reply(p.Activate(index));
            }
            else if (p.Kind == OcgPromptKind.SelectChain) host.Reply(p.Pass());
            else if (p.Kind == OcgPromptKind.SelectPlace) host.Reply(host.SuggestReply());
            else Assert.Fail("Unexpected Toy prompt " + p.Kind);
        }
        Assert.Fail("Could not equip all five Toys. " + host.Error);
    }

    [Test] public static void DarkVictoryBoardOffersBothChoicesAndReplacesSurrender()
    {
        using var host = DarkToyDuel();
        host.Reply(host.Prompt.EndPhase());
        Assert.IsTrue(host.VictoryPending, host.Error);
        DuelCanvasPrefabChecks.VerifyVictoryPanel(host);
    }

    [Test] public static void DeckOutDisablesOnlyTheVictoryEffectOfLaterToys()
    {
        using var host = DarkToyDuel();
        host.Reply(host.Prompt.EndPhase());
        Assert.IsTrue(host.VictoryPending, host.Error);
        Assert.AreEqual(1, host.FirstWinner);
        host.Bot[0] = true;
        int before = host.Replies.Count;
        Assert.IsFalse(host.BotTurn);
        host.Step();
        Assert.AreEqual(before, host.Replies.Count);
        host.Bot[0] = false;
        host.ContinueAfterVictory();
        Assert.AreEqual(0, host.PromptSeat);
        EquipAllFive(host);
        Assert.IsFalse(host.Prompt.Activatable.Exists(a => a.Card.Code == 79640));
    }

    [TestCase(-1, 1)]
    [TestCase(0, 0)]
    [TestCase(1, 1)]
    public static void NephilimFightEndsPlayAndKeepsDeclaredWinner(int declared, int expected)
    {
        using var host = DarkToyDuel(declared == 1 ? 1 : 0);
        if (declared >= 0)
        {
            EquipAllFive(host);
            host.Reply(host.Prompt.Activate(host.Prompt.Activatable.FindIndex(a => a.Card.Code == 79640)));
            for (int i = 0; i < 4 && host.AwaitingHuman && host.Prompt.Kind == OcgPromptKind.SelectChain; i++)
                host.Reply(host.Prompt.Pass());
            Assert.IsTrue(host.VictoryPending, host.Error);
            host.ContinueAfterVictory();
        }
        Assert.IsTrue(host.AwaitingHuman);
        host.EndNephilimFight();
        host.EndNephilimFight();
        Assert.AreEqual(1, host.Log.Count(e => e.Kind == OcgMsg.Win));
        using var restored = OcgDuelHost.Restore(host.CreateSave());
        foreach (var duel in new[] { host, restored })
        {
            Assert.IsFalse(duel.RestoreFailed, duel.Error);
            Assert.IsTrue(duel.Finished);
            Assert.IsFalse(duel.VictoryPending || duel.AwaitingHuman);
            Assert.AreEqual(declared, duel.FirstWinner);
            Assert.AreEqual(expected, duel.Winner);
        }
    }

    [Test] public static void DarkVictoryPausesOnceAndDisablesTheFinaleAcrossReloads()
    {
        using var host = DarkToyDuel();
        int finales = 0;
        host.StageNotified += (key, seat, args) => { if (key == "duel:79640:break_duelist") finales++; };
        EquipAllFive(host);
        int finale = host.Prompt.Activatable.FindIndex(a => a.Card.Code == 79640);
        Assert.GreaterOrEqual(finale, 0);
        host.Reply(host.Prompt.Activate(finale));
        for (int i = 0; i < 4 && host.AwaitingHuman && host.Prompt.Kind == OcgPromptKind.SelectChain; i++)
            host.Reply(host.Prompt.Pass());
        Assert.IsTrue(host.VictoryPending, host.Error);
        Assert.AreEqual(1, host.FirstWinner, "First player is table seat 1");
        Assert.AreEqual(1, finales);
        Assert.AreEqual(0x41, host.Log.Single(e => e.Kind == OcgMsg.WinIntercepted).Value);
        int replies = host.Replies.Count;
        host.Step();
        host.Reply(host.Prompt.Pass());
        Assert.AreEqual(replies, host.Replies.Count);

        OcgDuelHost Reload(OcgDuelHost source) => OcgDuelHost.Restore(
            Newtonsoft.Json.JsonConvert.DeserializeObject<OcgDuelSave>(
                Newtonsoft.Json.JsonConvert.SerializeObject(source.CreateSave())));
        using var pending = Reload(host);
        Assert.IsFalse(pending.RestoreFailed, pending.Error);
        Assert.IsTrue(pending.VictoryPending);
        pending.ContinueAfterVictory();
        void CheckContinued(OcgDuelHost duel)
        {
            Assert.IsFalse(duel.RestoreFailed, duel.Error);
            Assert.IsFalse(duel.VictoryPending);
            Assert.IsTrue(duel.AwaitingHuman);
            Assert.AreEqual(1, duel.FirstWinner);
            Assert.AreEqual(OcgPromptKind.IdleCommand, duel.Prompt.Kind);
            Assert.AreEqual(5, duel.Board.Players[0].SZone.Count(c => c != null));
            Assert.IsFalse(duel.Prompt.Activatable.Exists(a => a.Card.Code == 79640));
        }
        CheckContinued(pending);
        using var resumed = Reload(pending);
        CheckContinued(resumed);
        // The opponent has no cards left to draw. Deck-out must not interrupt continued play.
        resumed.Reply(resumed.Prompt.EndPhase());
        Assert.AreEqual(0, resumed.PromptSeat);
        Assert.IsTrue(resumed.AwaitingHuman, resumed.Error);
        Assert.AreEqual(1, resumed.FirstWinner);
        Assert.AreEqual(1, resumed.Log.Count(e => e.Kind == OcgMsg.WinIntercepted));
    }

    [TestCase(79640, "gag")]
    [TestCase(79641, "milker")]
    [TestCase(79642, "clit_sucker")]
    [TestCase(79643, "vibrator")]
    [TestCase(79644, "anal_plug")]
    public static void EndPhaseUsesPulseInsteadOfEquipmentText(int id, string trigger)
    {
        Play($"st({id}) d(39607,1)", (uint)id, end:true, notice:$"duel:{id}:{trigger}_pulse", intensity:1);
    }

    [Test] public static void SealedToyPulseCountsDistinctNamesOnly()
    {
        Play("st(79640) st(79641,1) st(79641,2) st(79643,3) st(79644,4) d(39607,1)",
            79640, end:true, notice:"duel:79640:gag_pulse", intensity:4);
    }

    [Test] public static void PlayerEquipment79640()
    {
        var p = Play("h(79640)",79640,notice:"duel:79640:gag",intensity:1);
        Assert.IsTrue(p[0].SZone.Any(c => c?.Code == 79640));
    }

    [Test] public static void PlayerEquipment79641()
    {
        var p = Play("h(79641)",79641,notice:"duel:79641:milker",intensity:1);
        Assert.IsTrue(p[0].SZone.Any(c => c?.Code == 79641));
    }

    [Test] public static void DiscardNarrationRequiresAnActualSelection()
    {
        var board = Play("st(79642,0,1) m(39609,0,1) h(39608) d(39607,1)", 79642,
            end:true, notice:"duel:79642:discard");
        Assert.IsTrue(board[0].Grave.Any(c => c.Code == 39608));
    }

    [Test] public static void PlayerEquipment79642()
    {
        var p = Play("h(79642)",79642,notice:"duel:79642:clit_sucker",intensity:1);
        Assert.IsTrue(p[0].SZone.Any(c => c?.Code == 79642));
    }

    [Test] public static void PlayerEquipment79643()
    {
        var p = Play("h(79643)",79643,notice:"duel:79643:vibrator",intensity:1);
        Assert.IsTrue(p[0].SZone.Any(c => c?.Code == 79643));
    }

    [Test] public static void PlayerEquipment79644()
    {
        var p = Play("h(79644)",79644,notice:"duel:79644:anal_plug",intensity:1);
        Assert.IsTrue(p[0].SZone.Any(c => c?.Code == 79644));
    }

    [Test] public static void NegateActivationEmitsCue()
    {
        var p = Play("st(79643,0,1) m(39609,0,1) h(39608) d(79641)", 39608, trigger: 79643,
            notice: "duel:79643:negate", intensity: 0);
        Assert.IsTrue(p[0].SZone.All(c => c == null), "79643 should negate 39608 so no toy is placed");
    }

    [Test] public static void NegateAttackEmitsCue()
    {
        Init();
        string script = "toy_negate_attack_79644.lua";
        var errors = new List<string>();
        var args = new List<int>();
        int matches = 0;
        void Capture(IntPtr handle, string text) => errors.Add(text);
        OcgLibrary.ScriptError += Capture;
        OcgLibrary.SetVirtualScript(script, Setup + "m(59680,0,0) st(79644,0,1) m(39609,0,1)\nDebug.ReloadFieldEnd()");
        try
        {
            using var duel = OcgDuel.Create(79644);
            Assert.IsTrue(duel.LoadScript(script), string.Join("\n", errors));
            duel.Start();
            var p = new OcgPrompt();
            bool attacked = false;
            for (int n = 0; n < 200 && !duel.Ended; n++)
            {
                duel.Process();
                Assert.IsEmpty(errors, string.Join("\n", errors));
                for (int i = 0; i < duel.Length;)
                {
                    int len = OcgMsg.Length(duel.Buffer, i);
                    Assert.Greater(len, 0);
                    if (duel.Buffer[i] == OcgMsg.StageNotify)
                    {
                        string key = OcgStage.ReadNotify(duel.Buffer, i, out _, args);
                        if (key.StartsWith("duel:"))
                        {
                            EraEventChecks.AssertDuelNotifyMatchesComPolarity(key, args[0], args.Count > 4 ? args[4] : 0);
                            if (key == "duel:79644:negate_attack")
                            {
                                matches++;
                                Assert.AreEqual(0, args[1]);
                            }
                        }
                    }
                    else if (OcgPrompt.IsPrompt(duel.Buffer[i]))
                    {
                        p.Parse(duel.Buffer, i);
                        if (p.Kind == OcgPromptKind.IdleCommand)
                        {
                            if (attacked)
                            {
                                Assert.AreEqual(1, matches, "Expected duel:79644:negate_attack once");
                                var board = new OcgBoard();
                                board.Read(duel, true);
                                Assert.AreEqual(8000, board.Players[1].LP, "Negated attack should deal no battle damage");
                                return;
                            }
                            duel.Respond(p.BattlePhase());
                        }
                        else if (p.Kind == OcgPromptKind.BattleCommand)
                        {
                            duel.Respond(attacked ? p.Main2() : p.Attack(0));
                            attacked = true;
                        }
                        else if (p.Kind == OcgPromptKind.EffectYesNo)
                            duel.Respond(p.Card.Code == 79644 ? p.Yes() : p.No());
                        else if (p.Kind == OcgPromptKind.SelectChain && p.Activatable.Exists(a => a.Card.Code == 79644))
                            duel.Respond(p.Chain(p.Activatable.FindIndex(a => a.Card.Code == 79644)));
                        else duel.Respond(OcgSimpleBot.Choose(p, 0, 0, null));
                    }
                    i += len;
                }
            }
            Assert.Fail("Battle did not finish for 79644 attack negation");
        }
        finally
        {
            OcgLibrary.RemoveVirtualScript(script);
            OcgLibrary.ScriptError -= Capture;
        }
    }

    const System.Reflection.BindingFlags ToyInstanceFields =
        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;

    static List<string> DispatchSealedToysEvent(
        int card,
        string trigger,
        string language,
        string counters,
        bool definedOpponent,
        out Dictionary<string, string> loc,
        out bool started,
        out int completed)
    {
        string root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        string dir = Path.Combine(root, "Mods", "OcgScriptsEra", "Events", "Sex", "EraDuel_nsfw");
        var data = JObject.Parse(File.ReadAllText(Path.Combine(dir, "EraSealedToys_Events.json")));
        var ev = data["Events"]["list"].Single(e =>
            e.SelectTokens("$.SelfValidator.chara_conditions[*]").Any(c => (string)c["parameters"][1] == "duelCardId" && (string)c["parameters"][2] == card.ToString())
            && e.SelectTokens("$.SelfValidator.chara_conditions[*]").Any(c => (string)c["parameters"][1] == "duelTrigger" && (string)c["parameters"][2] == trigger));
        var nodes = ev["events"];
        var lineType = (string)nodes.First(n => n["line"] != null)["$type"];
        foreach (var branch in nodes.Where(n => n.SelectTokens("options[*].apPreviews").Any()).ToArray())
        {
            var previewOpt = branch["options"].First(o => o["apPreviews"] != null);
            branch.Replace(new JObject
            {
                ["$type"] = lineType,
                ["label"] = (string)branch["label"],
                ["line"] = "",
                ["nextEntryLabel"] = (string)previewOpt["apSuccessLabel"]
            });
        }
        loc = JObject.Parse(File.ReadAllText(Path.Combine(dir, "EraSealedToys_Events_loc.json")))
            ["Dictionary"]["Entries"][language].ToObject<Dictionary<string, string>>();
        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        var oldCache = cache.GetValue(null);
        var dictionary = typeof(LocalizeDictionary).GetProperty(nameof(LocalizeDictionary.Instance));
        var oldDictionary = LocalizeDictionary.Instance;
        var campaign = scr_System_CampaignManager.current;
        var control = scr_System_CentralControl.current;
        var serializer = scr_System_Serializer.current;
        var time = scr_System_Time.current;
        var update = scr_UpdateHandler.current;
        var host = new UnityEngine.GameObject("SealedToys narration dispatch");
        host.SetActive(false);
        var actors = new Dictionary<int, Character_Trainable>();
        var extraNames = new Dictionary<string, string>(loc);
        Character_Trainable MakeActor(int id, string name, string baseId, bool temporary)
        {
            var actor = actors[id] = UnityEngine.ScriptableObject.CreateInstance<Character_Trainable>();
            typeof(Character_Trainable).GetField("referenceID", ToyInstanceFields).SetValue(actor, id);
            actor.BaseID = baseId;
            actor.isTemporaryActor = temporary;
            actor.FirstName = name;
            extraNames[name] = name;
            _ = actor.Stats;
            return actor;
        }
        try
        {
            dictionary.SetValue(null, host.AddComponent<LocalizeDictionary>());
            scr_System_CentralControl.current = host.AddComponent<scr_System_CentralControl>();
            scr_System_Time.current = host.AddComponent<scr_System_Time>();
            scr_System_CampaignManager.current = host.AddComponent<scr_System_CampaignManager>();
            typeof(scr_System_CampaignManager).GetField("Index_referenceID", ToyInstanceFields)
                .SetValue(scr_System_CampaignManager.current, actors);
            typeof(scr_System_CampaignManager).GetField("map", ToyInstanceFields)
                .SetValue(scr_System_CampaignManager.current, new Map_Instance());
            var room = new Room_Instance();
            typeof(Room_Instance).GetField("refID", ToyInstanceFields).SetValue(room, 1);
            scr_System_CampaignManager.current.Map.AddRoom(room);
            scr_System_CampaignManager.current.ChangeCurrentRoom(room);
            scr_UpdateHandler.current = host.AddComponent<scr_UpdateHandler>();
            scr_UpdateHandler.current.Updating = true;
            scr_System_Serializer.current = host.AddComponent<scr_System_Serializer>();
            var master = scr_System_Serializer.current.MasterList =
                Newtonsoft.Json.JsonConvert.DeserializeObject<MasterList>(data.ToString(), UtilityEX.SerializerSettings);
            master.Events.OnAfterDeserialize();
            master.Events.RegisterAllID(new List<string>());
            MakeActor(0, "Host", "era_duel_1950", false);
            var owner = MakeActor(1, "Duelist", "era_duel_1951", false);
            var opp = MakeActor(2, "Ecclesia", definedOpponent ? "era_duel_1880" : "temp_generated", !definedOpponent);
            var scopes = new Dictionary<string, List<Character_Trainable>>
            {
                ["duelOwner"] = new List<Character_Trainable> { owner },
                ["duelOpponent"] = new List<Character_Trainable> { opp }
            };
            var values = new Dictionary<string, List<string>>
            {
                ["duelCardId"] = new List<string> { card.ToString() },
                ["duelTrigger"] = new List<string> { trigger },
                ["duelCounters"] = new List<string> { counters }
            };
            cache.SetValue(null, extraNames);
            var lines = new List<string>();
            int done = 0;
            started = EraDuelEvents.TryStartTrigger(actors[0], scopes, values, () => done++, lines.Add);
            completed = done;
            return lines;
        }
        finally
        {
            scr_UpdateHandler.current = update;
            scr_System_CampaignManager.current = campaign;
            scr_System_Serializer.current = serializer;
            scr_System_CentralControl.current = control;
            scr_System_Time.current = time;
            dictionary.SetValue(null, oldDictionary);
            cache.SetValue(null, oldCache);
            foreach (var actor in actors.Values) UnityEngine.Object.DestroyImmediate(actor);
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    [TestCase(79640, "gag", "ed_79640_gag_L161", "ed_79640_gag_pulse_L184", "zh-cn")]
    [TestCase(79640, "gag", "ed_79640_gag_L161", "ed_79640_gag_pulse_L184", "en-us")]
    [TestCase(79641, "milker", "ed_79641_milker_L124", "ed_79641_milker_pulse_L162", "zh-cn")]
    [TestCase(79641, "milker", "ed_79641_milker_L124", "ed_79641_milker_pulse_L162", "en-us")]
    [TestCase(79642, "clit_sucker", "ed_79642_clit_sucker_L143", "ed_79642_clit_sucker_pulse_L187", "zh-cn")]
    [TestCase(79642, "clit_sucker", "ed_79642_clit_sucker_L143", "ed_79642_clit_sucker_pulse_L187", "en-us")]
    [TestCase(79643, "vibrator", "ed_79643_vibrator_L141", "ed_79643_vibrator_pulse_L183", "zh-cn")]
    [TestCase(79643, "vibrator", "ed_79643_vibrator_L141", "ed_79643_vibrator_pulse_L183", "en-us")]
    [TestCase(79644, "anal_plug", "ed_79644_anal_plug_L138", "ed_79644_anal_plug_pulse_L176", "zh-cn")]
    [TestCase(79644, "anal_plug", "ed_79644_anal_plug_L138", "ed_79644_anal_plug_pulse_L176", "en-us")]
    public static void SealedToysEquipAndPulseNarrationMatchesSource(
        int card, string trigger, string equipKey, string pulseKey, string language)
    {
        var equipLines = DispatchSealedToysEvent(card, trigger, language, "1", true, out var loc, out bool started, out int completed);
        Assert.IsTrue(started, $"{card}:{trigger} ({language}) should start");
        Assert.AreEqual(1, completed);
        CollectionAssert.AreEqual(new[] { loc[equipKey].Replace("$receiver.firstname$", "Ecclesia") }, equipLines);

        var pulseLines = DispatchSealedToysEvent(card, trigger + "_pulse", language, "4", true, out _, out started, out completed);
        Assert.IsTrue(started, $"{card}:{trigger}_pulse ({language}) should start");
        Assert.AreEqual(1, completed);
        CollectionAssert.AreEqual(new[] { loc[pulseKey].Replace("$receiver.firstname$", "Ecclesia") }, pulseLines);
        Assert.AreNotEqual(equipLines[0], pulseLines[0], "Placement and End Phase pulse must use distinct source lines");

        var skipped = DispatchSealedToysEvent(card, trigger, language, "1", false, out _, out started, out completed);
        Assert.IsFalse(started, "Undefined opponent must skip SealedToys narration");
        Assert.AreEqual(0, completed);
        Assert.IsEmpty(skipped);
    }

    [TestCase("zh-cn")]
    [TestCase("en-us")]
    public static void SealedToysFinalePrintsOpeningAllFiveDevicesAndClosingLine(string language)
    {
        var lines = DispatchSealedToysEvent(79640, "break_duelist", language, "5", true, out var loc, out bool started, out int completed);
        Assert.IsTrue(started, $"79640:break_duelist ({language}) should start");
        Assert.AreEqual(1, completed);
        string[] expectedKeys =
        {
            "ed_79640_break_duelist_L114",
            "ed_79640_break_duelist_L115",
            "ed_79640_break_duelist_L116",
            "ed_79640_break_duelist_L117",
            "ed_79640_break_duelist_L118",
            "ed_79640_break_duelist_L119",
            "ed_79640_break_duelist_L135"
        };
        CollectionAssert.AreEqual(
            expectedKeys.Select(k => loc[k].Replace("$receiver.firstname$", "Ecclesia")).ToArray(),
            lines);

        var skipped = DispatchSealedToysEvent(79640, "break_duelist", language, "5", false, out _, out started, out completed);
        Assert.IsFalse(started);
        Assert.AreEqual(0, completed);
        Assert.IsEmpty(skipped);
    }

    [TestCase(79642, "discard", "ed_79642_discard_L157", "zh-cn")]
    [TestCase(79642, "discard", "ed_79642_discard_L157", "en-us")]
    [TestCase(79643, "negate", "ed_79643_negate_L156", "zh-cn")]
    [TestCase(79643, "negate", "ed_79643_negate_L156", "en-us")]
    [TestCase(79644, "negate_attack", "ed_79644_negate_attack_L153", "zh-cn")]
    [TestCase(79644, "negate_attack", "ed_79644_negate_attack_L153", "en-us")]
    public static void SealedToysCueOnlyEventsPrintSourceLineInBothLanguages(
        int card, string trigger, string key, string language)
    {
        var lines = DispatchSealedToysEvent(card, trigger, language, "0", true, out var loc, out bool started, out int completed);
        Assert.IsTrue(started, $"{card}:{trigger} ({language}) should start");
        Assert.AreEqual(1, completed);
        CollectionAssert.AreEqual(new[] { loc[key].Replace("$receiver.firstname$", "Ecclesia") }, lines);

        var skipped = DispatchSealedToysEvent(card, trigger, language, "0", false, out _, out started, out completed);
        Assert.IsFalse(started);
        Assert.AreEqual(0, completed);
        Assert.IsEmpty(skipped);
    }

    internal static void Playout(string module)
    {
        var mod = Init();
        var deck = JObject.Parse(File.ReadAllText(Path.Combine(mod,"Presets","Decks","ERAOCG",module+".json")));
        uint[] Expand(string zone) => deck[zone].SelectMany(c => Enumerable.Repeat((uint)c["id"], (int)c["copies"])).ToArray();
        var main = Expand("main");
        var extra = Expand("extra");
        EraCatalogChecks.CheckPresetSize(main.Length, extra.Length, module);
        var all = main.Concat(extra).Distinct().ToArray();
        foreach (uint code in all) Assert.IsTrue(OcgDuelHost.Supports(code), code.ToString());
        var errors = new List<string>();
        void Capture(IntPtr handle,string text) => errors.Add(text);
        OcgLibrary.ScriptError += Capture;
        try
        {
            using var host = new OcgDuelHost(79640,new[] {main,main.ToArray()},new[] {extra,extra.ToArray()},
                0,true,true,genders:OcgDuelHost.GenderTable(all,null));
            host.Level[0] = host.Level[1] = OcgBotLevel.Simple;
            for (int i=0; i<4000 && !host.Finished; i++) host.Step();
            Assert.IsEmpty(errors,string.Join("\n",errors));
            Assert.IsNull(host.Error);
            Assert.IsTrue(host.Finished);
        }
        finally { OcgLibrary.ScriptError -= Capture; }
    }

    [Test] public static void ToyPreset() => Playout("EraSealedToys");
}

public static class OcgSugarRushChecks
{
    [Test] public static void InspectBothDuelistsAfterChocolateAndRestore()
    {
        OcgSealedToysChecks.Init();
        uint[] deck = { 79680, 89631139, 89631139, 89631139, 89631139 };
        var rows = new[] {
            new OcgLibrary.CardRow { code = 100068, type = 17, level = 4, atk = 1500, attribute = 32, race = 1 },
            default
        };
        foreach (int first in new[] { 0, 1 })
        {
            using var host = new OcgDuelHost(79680, new[] { deck, deck }, new[] { Array.Empty<uint>(), Array.Empty<uint>() },
                first, false, false, duelistCodes: new[] { 100068, 89631139 }, duelistRows: rows,
                genders: new Dictionary<int, int> { [100068] = 2, [89631139] = 1 });
            Assert.IsNull(host.DuelistSnapshot(first));
            host.ResponseMode = OcgResponseMode.Off;
            host.Advance();
            Assert.AreEqual(OcgPromptKind.IdleCommand, host.Prompt.Kind);
            Assert.IsEmpty(host.DuelistSnapshot(1 - first).Counters);
            var committed = new List<(string key, int seat)>();
            host.StageNotified += (key, seat, args) =>
            {
                if (key == "duel:79680:sugar_drug")
                    CollectionAssert.AreEqual(new[] { 79680, 1, 0 }, args);
                else if (key == "player_counter")
                    CollectionAssert.AreEqual(new[] { 1, 0x1e08 }, args);
                else return;
                committed.Add((key, seat));
            };
            int index = host.Prompt.Activatable.FindIndex(a => a.Card.Code == 79680);
            Assert.GreaterOrEqual(index, 0);
            host.Reply(host.Prompt.Activate(index));
            for (int n = 0; n < 20 && host.Prompt.Kind != OcgPromptKind.IdleCommand; n++)
            {
                var prompt = host.Prompt;
                if (prompt.Kind == OcgPromptKind.SelectChain) host.Reply(prompt.Pass());
                else if (prompt.Kind == OcgPromptKind.SelectPlace) host.Reply(host.SuggestReply());
                else if (prompt.Kind == OcgPromptKind.YesNo) host.Reply(prompt.No());
                else Assert.Fail("Unexpected Chocolate prompt " + prompt.Kind);
            }
            void Inspect(OcgDuelHost duel)
            {
                Assert.AreEqual(OcgPromptKind.IdleCommand, duel.Prompt.Kind);
                int replies = duel.Replies.Count;
                int log = duel.Log.Count;
                Assert.AreEqual(1500, duel.DuelistSnapshot(0).Attack);
                Assert.AreEqual(2, duel.DuelistSnapshot(0).Gender);
                Assert.AreEqual(3000, duel.DuelistSnapshot(1).Attack);
                Assert.IsEmpty(duel.DuelistSnapshot(first).Counters);
                var target = duel.DuelistSnapshot(1 - first);
                CollectionAssert.AreEqual(new uint[] { 0x11e08 }, target.Counters);
                Assert.AreSame(target, duel.DuelistSnapshot(1 - first));
                Assert.AreEqual(replies, duel.Replies.Count);
                Assert.AreEqual(log, duel.Log.Count);
            }
            Inspect(host);
            CollectionAssert.AreEqual(new[] { ("duel:79680:sugar_drug", first), ("player_counter", 1 - first) }, committed);
            using var restored = OcgDuelHost.Restore(host.CreateSave());
            Assert.IsFalse(restored.RestoreFailed, restored.Error);
            Inspect(restored);
            const string script = "duelist_status_fixture.lua";
            OcgLibrary.SetVirtualScript(script, @"
Duel.RegisterFlagEffect(0,99631,0,0,1,2)
Duel.RegisterFlagEffect(0,79606,0,0,1,19)
Duel.RegisterFlagEffect(0,0x1e0b,0,0,1,4)
Duel.SkipPhase(0,PHASE_BATTLE,RESET_PHASE+PHASE_END,1)");
            try { Assert.IsTrue(restored.Duel.LoadScript(script)); }
            finally { OcgLibrary.RemoveVirtualScript(script); }
            var active = restored.DuelistSnapshot(first);
            Assert.AreEqual(2, active.HypnosisStage);
            Assert.AreEqual(19, active.CountdownTurns);
            CollectionAssert.Contains(active.Counters, 0x41e0bu);
            CollectionAssert.Contains(active.PlayerEffects, 183);
            Assert.AreEqual(0, restored.DuelistSnapshot(1 - first).HypnosisStage);
        }
    }

    [Test] public static void SugarPreset() => OcgSealedToysChecks.Playout("EraSugarRush");

    [Test] public static void PusherSearchesAtThreshold()
    {
        var p = OcgSealedToysChecks.Play("h(79686) d(79682) d(79685) Debug.SetPlayerInfo(1,20000,0,0)",79686);
        CollectionAssert.AreEquivalent(new uint[]{79682,79685},p[0].Hand.Select(c=>c.Code));
    }

    [Test] public static void ParadiseUsesAllPlayerCounters()
    {
        var p = OcgSealedToysChecks.Play("h(79685) Era.Sugar.change(1,4)",79685);
        Assert.AreEqual(10000,p[1].LP);
        OcgSealedToysChecks.Play("h(79685) Era.Sugar.change(1,44)",79685,win:0x40);
    }

    [Test] public static void RevivedFriendRetainsDefenseAndDestructionReplacement()
    {
        const string setup = @"h(79681) m(39607,0,1) Era.Sugar.change(1,2)
local e=Effect.GlobalEffect()
e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
e:SetCode(EVENT_CHAIN_END)
e:SetOperation(function(e)
  e:Reset()
  local t=Duel.GetMatchingGroup(Era.Sugar.friend,0,LOCATION_MZONE,0,nil):GetFirst()
  assert(Duel.SendtoGrave(t,REASON_EFFECT)==1 and t:IsLocation(LOCATION_GRAVE))
  assert(Duel.SpecialSummon(t,0,0,0,false,false,POS_FACEUP_DEFENSE)==1)
  assert(t:GetDefense()==600)
  Duel.Destroy(t,REASON_EFFECT)
end)
Duel.RegisterEffect(e,0)";
        var p = OcgSealedToysChecks.Play(setup,79681,monster:true,verify:"assert(Era.Sugar.player(1)==1)");
        Assert.AreEqual(2,p[0].MZone.Count(c=>c?.Code==179680 && c.Defense==300));
    }

    [Test] public static void FriendReplacesDestruction()
    {
        const string setup = @"h(79681) m(39607,0,1) Era.Sugar.change(1,1)
local e=Effect.GlobalEffect()
e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
e:SetCode(EVENT_CHAIN_END)
e:SetOperation(function(e)
  e:Reset()
  local g=Duel.GetMatchingGroup(Era.Sugar.friend,0,LOCATION_MZONE,0,nil)
  assert(g:GetCount()==2)
  Duel.Destroy(g:GetFirst(),REASON_EFFECT)
end)
Duel.RegisterEffect(e,0)";
        var p=OcgSealedToysChecks.Play(setup,79681,monster:true,verify:"assert(Era.Sugar.player(1)==0)");
        Assert.AreEqual(2,p[0].MZone.Count(c=>c?.Code==179680));
    }

    [Test] public static void TruckStaysInFieldZone()
    {
        var p = OcgSealedToysChecks.Play("h(79684)",79684);
        Assert.AreEqual(79684u,p[0].SZone[5].Code);
    }

    [Test] public static void TruckRecyclesTwoOnActivation()
    {
        var p = OcgSealedToysChecks.Play("st(79684,5) h(79680) g(99681) g(99682) d(39607)",79680,79684);
        Assert.AreEqual(1,p[0].HandCount);
        Assert.AreEqual(1,p[0].GraveCount);
        Assert.AreEqual(2,p[0].DeckCount);
    }

    [Test] public static void CastellaSummonsTwoFriendsWithLiveDefense()
    {
        var p = OcgSealedToysChecks.Play("h(79681) m(39607,0,1) Era.Sugar.change(1,2)",79681,monster:true,
            notice:"duel:79681:sugar_drug",target:39607,intensity:1);
        Assert.AreEqual(8300,p[1].LP);
        Assert.AreEqual(2,p[0].MZone.Count(c=>c?.Code == 179680 && c.Defense == 600));
    }

    [Test] public static void PlayerBranch79680()
    {
        var p = OcgSealedToysChecks.Play("h(79680) d(79685) d(79685) d(79685) g(79680) st(79684,5,1)",79680,
            notice:"duel:79680:sugar_drug", intensity:1,
            verify:"assert(Era.Sugar.player(1)==1)");
        Assert.AreEqual(8100,p[1].LP);
    }

    [Test] public static void PlayerBranch79681()
    {
        var p = OcgSealedToysChecks.Play("h(79681) d(79685) d(79685) d(79685) g(79680) st(79684,5,1)",79681,
            notice:"duel:79681:sugar_drug", intensity:1,
            verify:"assert(Era.Sugar.player(1)==1)");
        Assert.AreEqual(8100,p[1].LP);
    }

    [Test] public static void PlayerBranch79682()
    {
        var p = OcgSealedToysChecks.Play("h(79682) d(79685) d(79685) d(79685) g(79680) st(79684,5,1)",79682,
            notice:"duel:79682:sugar_drug", intensity:1,
            verify:"assert(Era.Sugar.player(1)==1)");
        Assert.AreEqual(8100,p[1].LP);
    }

    [Test] public static void PlayerBranch99680()
    {
        var p = OcgSealedToysChecks.Play("Debug.AddCard(99680,0,0,LOCATION_SZONE,0,POS_FACEDOWN) d(79685) d(79685) d(79685) g(79680) st(79684,5,1)",99680,
            notice:"duel:99680:sugar_drug", intensity:1,
            verify:"assert(Era.Sugar.player(1)==1)");
        Assert.AreEqual(8100,p[1].LP);
    }

    [Test] public static void PlayerBranch99681()
    {
        var p = OcgSealedToysChecks.Play("Debug.AddCard(99681,0,0,LOCATION_SZONE,0,POS_FACEDOWN) d(79685) d(79685) d(79685) g(79680) st(79684,5,1)",99681,
            notice:"duel:99681:sugar_drug", intensity:1,
            verify:"assert(Era.Sugar.player(1)==1)");
        Assert.AreEqual(8100,p[1].LP);
    }

    [Test] public static void PlayerBranch99682()
    {
        var p = OcgSealedToysChecks.Play("Debug.AddCard(99682,0,0,LOCATION_SZONE,0,POS_FACEDOWN) d(79685) d(79685) d(79685) g(79680) st(79684,5,1)",99682,
            notice:"duel:99682:sugar_drug", intensity:1,
            verify:"assert(Era.Sugar.player(1)==1)");
        Assert.AreEqual(8100,p[1].LP);
    }

    [Test] public static void ChocolateReportsNewDuelistTotalWhenAlreadyMarked()
    {
        var p = OcgSealedToysChecks.Play("h(79680) Era.Sugar.change(1,2)", 79680,
            notice: "duel:79680:sugar_drug", intensity: 3, verify: "assert(Era.Sugar.player(1)==3)");
        Assert.AreEqual(8300, p[1].LP);
    }

    [Test] public static void ChefAddsCounterInResponse()
    {
        OcgSealedToysChecks.Play("m(59680) h(79680)",79680,59680,verify:"assert(Era.Sugar.player(1)==2)");
    }

    [Test] public static void BartenderAddsOverlayAndHeals()
    {
        var p=OcgSealedToysChecks.Play("m(59681) h(79680)",79680,59681,
            verify:"assert(Duel.GetFieldCard(0,LOCATION_MZONE,0):GetOverlayCount()==1)");
        Assert.AreEqual(8500,p[0].LP);
        Assert.AreEqual(8600,p[1].LP);
    }

    [Test] public static void PharmacistCyclesTwoCards()
    {
        var p=OcgSealedToysChecks.Play("m(59682) h(79680) d(79685) d(79685)",79680,59682);
        Assert.AreEqual(2,p[0].Grave.Count(c=>c.Code==79685));
    }

    [Test] public static void SugarRushRespondersOrderChainTogether()
    {
        string root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        OcgLibrary.InitializeDefault(Path.Combine(root, "Data"));
        string mod = Path.Combine(root, "Mods", "OcgScriptsEra");
        foreach (string module in new[] { "EraSealedToys", "EraSugarRush", "EraSlaveTokens" })
            OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(mod, "Cards", "ERAOCG_nsfw", module + ".json")));

        const string setup = @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(59680,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.AddCard(59681,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK,true)
Debug.AddCard(59682,0,0,LOCATION_MZONE,2,POS_FACEUP_ATTACK,true)
Debug.AddCard(79684,0,0,LOCATION_SZONE,5,POS_FACEUP,true)
Debug.AddCard(79680,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(99681,0,0,LOCATION_GRAVE,0,POS_FACEUP,true)
Debug.AddCard(99682,0,0,LOCATION_GRAVE,0,POS_FACEUP,true)
Debug.AddCard(79685,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(79685,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(79685,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()";
        var order = new uint[] { 59680, 59681, 59682, 79684 };
        var chained = new List<uint>();
        var errors = new List<string>();
        void Capture(IntPtr handle, string text) => errors.Add(text);
        OcgLibrary.ScriptError += Capture;
        OcgLibrary.SetVirtualScript("sugar_segoc.lua", setup);
        try
        {
            using var duel = OcgDuel.Create(59680);
            Assert.IsTrue(duel.LoadScript("sugar_segoc.lua"), string.Join("\n", errors));
            duel.Start();
            var p = new OcgPrompt();
            bool activated = false;
            OcgPlayerBoard[] endBoard = null;
            for (int n = 0; n < 300 && !duel.Ended && endBoard == null; n++)
            {
                duel.Process();
                Assert.IsEmpty(errors, string.Join("\n", errors));
                for (int i = 0; i < duel.Length;)
                {
                    int len = OcgMsg.Length(duel.Buffer, i);
                    Assert.Greater(len, 0);
                    if (OcgPrompt.IsPrompt(duel.Buffer[i]))
                    {
                        p.Parse(duel.Buffer, i);
                        if (p.Kind == OcgPromptKind.IdleCommand)
                        {
                            if (activated)
                            {
                                OcgLibrary.SetVirtualScript("sugar_segoc.lua",
                                    "assert(Era.Sugar.player(1)==2) assert(Duel.GetFieldCard(0,LOCATION_MZONE,1):GetOverlayCount()==1)");
                                Assert.IsTrue(duel.LoadScript("sugar_segoc.lua"), string.Join("\n", errors));
                                var board = new OcgBoard();
                                board.Read(duel, true);
                                endBoard = board.Players;
                                break;
                            }
                            int k = p.Activatable.FindIndex(a => a.Card.Code == 79680);
                            Assert.GreaterOrEqual(k, 0, "Expected 79680 activatable");
                            duel.Respond(p.Activate(k));
                            activated = true;
                        }
                        else if (p.Kind == OcgPromptKind.SelectChain && p.Player == 0 && p.Activatable.Count > 0 && activated && chained.Count < order.Length)
                        {
                            uint next = order[chained.Count];
                            for (int r = chained.Count; r < order.Length; r++)
                                Assert.IsTrue(p.Activatable.Exists(a => a.Card.Code == order[r]),
                                    $"Expected remaining trigger {order[r]} in SEGOC prompt after chaining [{string.Join(",", chained)}], got [{string.Join(",", p.Activatable.Select(a => a.Card.Code))}]");
                            int idx = p.Activatable.FindIndex(a => a.Card.Code == next);
                            chained.Add(next);
                            duel.Respond(p.Chain(idx));
                        }
                        else if (p.Kind == OcgPromptKind.SelectChain) duel.Respond(p.Pass());
                        else if (p.Kind == OcgPromptKind.YesNo) duel.Respond(p.Yes());
                        else duel.Respond(OcgSimpleBot.Choose(p, 0, 0, null));
                    }
                    i += len;
                }
            }
            Assert.NotNull(endBoard, "Duel did not return to IdleCommand");
            CollectionAssert.AreEqual(order, chained, "All 4 Sugar Rush triggers should chain in player-chosen SEGOC order");
            Assert.AreEqual(8500, endBoard[0].LP);
            Assert.AreEqual(8600, endBoard[1].LP);
            Assert.AreEqual(1, endBoard[0].HandCount);
            Assert.AreEqual(3, endBoard[0].GraveCount);
            Assert.AreEqual(2, endBoard[0].DeckCount);
        }
        finally { OcgLibrary.ScriptError -= Capture; }
    }

    [Test] public static void PlayerHappyCounterEmitsSystemNotify()
    {
        string root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        OcgLibrary.InitializeDefault(Path.Combine(root, "Data"));
        string mod = Path.Combine(root, "Mods", "OcgScriptsEra");
        foreach (string module in new[] { "EraSealedToys", "EraSugarRush", "EraSlaveTokens" })
            OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(mod, "Cards", "ERAOCG_nsfw", module + ".json")));

        const string setup = @"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(59680,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK,true)
Debug.AddCard(79680,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.ReloadFieldEnd()";
        var notices = new List<(int player, int delta, int counter)>();
        var order = new List<string>();
        var vals = new List<int>();
        var errors = new List<string>();
        void Capture(IntPtr handle, string text) => errors.Add(text);
        OcgLibrary.ScriptError += Capture;
        OcgLibrary.SetVirtualScript("sugar_player_counter.lua", setup);
        try
        {
            using var duel = OcgDuel.Create(59681);
            Assert.IsTrue(duel.LoadScript("sugar_player_counter.lua"), string.Join("\n", errors));
            duel.Start();
            var p = new OcgPrompt();
            bool activated = false;
            bool finished = false;
            for (int n = 0; n < 300 && !duel.Ended && !finished; n++)
            {
                duel.Process();
                Assert.IsEmpty(errors, string.Join("\n", errors));
                for (int i = 0; i < duel.Length;)
                {
                    int len = OcgMsg.Length(duel.Buffer, i);
                    Assert.Greater(len, 0);
                    if (duel.Buffer[i] == OcgMsg.StageNotify)
                    {
                        string key = OcgStage.ReadNotify(duel.Buffer, i, out int who, vals);
                        if (key == "player_counter" || key.EndsWith(":sugar_drug", StringComparison.Ordinal))
                            order.Add(key);
                        if (key == "player_counter" && vals.Count >= 2)
                            notices.Add((who, vals[0], vals[1]));
                    }
                    else if (OcgPrompt.IsPrompt(duel.Buffer[i]))
                    {
                        p.Parse(duel.Buffer, i);
                        if (p.Kind == OcgPromptKind.IdleCommand)
                        {
                            if (activated) { finished = true; break; }
                            duel.Respond(p.Activate(p.Activatable.FindIndex(a => a.Card.Code == 79680)));
                            activated = true;
                        }
                        else if (p.Kind == OcgPromptKind.SelectChain && p.Player == 0 && p.Activatable.Exists(a => a.Card.Code == 59680))
                            duel.Respond(p.Chain(p.Activatable.FindIndex(a => a.Card.Code == 59680)));
                        else if (p.Kind == OcgPromptKind.SelectChain) duel.Respond(p.Pass());
                        else if (p.Kind == OcgPromptKind.YesNo) duel.Respond(p.No());
                        else duel.Respond(OcgSimpleBot.Choose(p, 0, 0, null));
                    }
                    i += len;
                }
            }
            Assert.IsTrue(finished, "Duel did not return to IdleCommand");
            CollectionAssert.AreEqual(new[] { "duel:79680:sugar_drug", "player_counter", "player_counter" }, order,
                "Only Chocolate triggers the event. Chef adds a second counter after resolution.");
            Assert.AreEqual(2, notices.Count, "Expected player_counter notice for both 79680 and 59680");
            foreach (var notice in notices)
            {
                Assert.AreEqual(1, notice.player);
                Assert.AreEqual(1, notice.delta);
                Assert.AreEqual(0x1e08, notice.counter);
            }
        }
        finally { OcgLibrary.ScriptError -= Capture; }
    }

    const System.Reflection.BindingFlags SugarInstanceFields =
        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;

    static List<string> DispatchSugarRushEvent(
        int card,
        string trigger,
        string language,
        bool definedTarget,
        out Dictionary<string, string> loc,
        out bool started,
        out int completed,
        out float aphrodisiacSeverity,
        bool throughSession = false)
    {
        string root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        string dir = Path.Combine(root, "Mods", "OcgScriptsEra", "Events", "Sex", "EraDuel_nsfw");
        var data = JObject.Parse(File.ReadAllText(Path.Combine(dir, "EraSugarRush_Events.json")));
        var ev = data["Events"]["list"].Single(e =>
            e.SelectTokens("$.SelfValidator.chara_conditions[*]").Any(c => (string)c["parameters"][1] == "duelCardId" && (string)c["parameters"][2] == card.ToString())
            && e.SelectTokens("$.SelfValidator.chara_conditions[*]").Any(c => (string)c["parameters"][1] == "duelTrigger" && (string)c["parameters"][2] == trigger));
        var nodes = ev["events"];
        var lineType = (string)nodes.First(n => n["line"] != null)["$type"];
        foreach (var branch in nodes.Where(n => n.SelectTokens("options[*].apPreviews").Any()).ToArray())
        {
            var previewOpt = branch["options"].First(o => o["apPreviews"] != null);
            branch.Replace(new JObject
            {
                ["$type"] = lineType,
                ["label"] = (string)branch["label"],
                ["line"] = "",
                ["nextEntryLabel"] = (string)previewOpt["apSuccessLabel"]
            });
        }
        loc = JObject.Parse(File.ReadAllText(Path.Combine(dir, "EraSugarRush_Events_loc.json")))
            ["Dictionary"]["Entries"][language].ToObject<Dictionary<string, string>>();
        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        var oldCache = cache.GetValue(null);
        var dictionary = typeof(LocalizeDictionary).GetProperty(nameof(LocalizeDictionary.Instance));
        var oldDictionary = LocalizeDictionary.Instance;
        var campaign = scr_System_CampaignManager.current;
        var control = scr_System_CentralControl.current;
        var serializer = scr_System_Serializer.current;
        var time = scr_System_Time.current;
        var update = scr_UpdateHandler.current;
        var host = new UnityEngine.GameObject("SugarRush narration dispatch");
        host.SetActive(false);
        var actors = new Dictionary<int, Character_Trainable>();
        var extraNames = new Dictionary<string, string>(loc);
        Character_Trainable MakeActor(int id, string name, string baseId, bool temporary)
        {
            var actor = actors[id] = UnityEngine.ScriptableObject.CreateInstance<Character_Trainable>();
            typeof(Character_Trainable).GetField("referenceID", SugarInstanceFields).SetValue(actor, id);
            actor.BaseID = baseId;
            actor.isTemporaryActor = temporary;
            actor.FirstName = name;
            extraNames[name] = name;
            _ = actor.Stats;
            return actor;
        }
        try
        {
            dictionary.SetValue(null, host.AddComponent<LocalizeDictionary>());
            scr_System_CentralControl.current = host.AddComponent<scr_System_CentralControl>();
            scr_System_Time.current = host.AddComponent<scr_System_Time>();
            scr_System_CampaignManager.current = host.AddComponent<scr_System_CampaignManager>();
            typeof(scr_System_CampaignManager).GetField("Index_referenceID", SugarInstanceFields)
                .SetValue(scr_System_CampaignManager.current, actors);
            typeof(scr_System_CampaignManager).GetField("map", SugarInstanceFields)
                .SetValue(scr_System_CampaignManager.current, new Map_Instance());
            var room = new Room_Instance();
            typeof(Room_Instance).GetField("refID", SugarInstanceFields).SetValue(room, 1);
            scr_System_CampaignManager.current.Map.AddRoom(room);
            scr_System_CampaignManager.current.ChangeCurrentRoom(room);
            scr_UpdateHandler.current = host.AddComponent<scr_UpdateHandler>();
            scr_UpdateHandler.current.Updating = true;
            scr_System_Serializer.current = host.AddComponent<scr_System_Serializer>();
            var master = scr_System_Serializer.current.MasterList =
                Newtonsoft.Json.JsonConvert.DeserializeObject<MasterList>(data.ToString(), UtilityEX.SerializerSettings);
            var parser = Newtonsoft.Json.JsonSerializer.Create(new Newtonsoft.Json.JsonSerializerSettings
                { TypeNameHandling = Newtonsoft.Json.TypeNameHandling.Auto });
            var statusDoc = JObject.Parse(File.ReadAllText(Path.Combine(root, "Data", "PawnDefs", "Chara_Status_Sex.json")));
            master.Status = statusDoc["Status"].ToObject<Index_Status>(parser);
            master.Status.RegisterAllID(new List<string>());
            master.Events.OnAfterDeserialize();
            master.Events.RegisterAllID(new List<string>());
            MakeActor(0, "Host", "era_duel_1950", false);
            var owner = MakeActor(1, "Duelist", "era_duel_1951", false);
            var target = MakeActor(2, "Ecclesia", definedTarget ? "era_duel_1880" : "temp_generated", !definedTarget);
            var scopes = new Dictionary<string, List<Character_Trainable>>
            {
                ["duelOwner"] = new List<Character_Trainable> { owner },
                ["duelTargets"] = new List<Character_Trainable> { target }
            };
            var values = new Dictionary<string, List<string>>
            {
                ["duelCardId"] = new List<string> { card.ToString() },
                ["duelTrigger"] = new List<string> { trigger },
                ["duelCounters"] = new List<string> { "3" }
            };
            cache.SetValue(null, extraNames);
            if (throughSession)
            {
                var board = JObject.Parse(File.ReadAllText(Path.Combine(root, "Data", "Dictionary_UI", "dictionary_DuelBoard.json")));
                extraNames["duel_Board_happy_gain"] = (string)board["Dictionary"]["Entries"][language]["duel_Board_happy_gain"];
                var roster = new MistEra.Duels.EraDuelRoster();
                roster.Configure(Array.Empty<CardsDB.CardInfo>());
                roster.BindDuelist(0, 1);
                roster.BindDuelist(1, 2);
                typeof(MistEra.Duels.EraDuelRoster).GetField("practiceCopies", SugarInstanceFields)
                    .SetValue(roster, new Dictionary<int, int> { [1] = 1, [2] = 2 });
                uint[] deck = { 79680, 89631139, 89631139, 89631139, 89631139 };
                using var duel = new OcgDuelHost(79680, new[] { deck, deck }, new[] { Array.Empty<uint>(), Array.Empty<uint>() }, 0, false, false);
                var session = new DuelSession { duelRoster = roster, ocgHost = duel };
                var notify = typeof(DuelSession).GetMethod("OnOcgStageNotified", SugarInstanceFields);
                var busy = typeof(DuelSession).GetField("runningOcgEvent", SugarInstanceFields);
                var cm = scr_System_CampaignManager.current;
                int before = cm.Logs.Count;
                busy.SetValue(session, true);
                notify.Invoke(session, new object[] { "duel:79680:sugar_drug", 0, new[] { 79680, 1, 0 } });
                notify.Invoke(session, new object[] { "player_counter", 1, new[] { 1, 0x1e08 } });
                notify.Invoke(session, new object[] { "player_counter", 1, new[] { -1, 0x1e08 } });
                Assert.AreEqual(before, cm.Logs.Count);
                busy.SetValue(session, false);
                typeof(DuelSession).GetMethod("PumpOcgEvents", SugarInstanceFields).Invoke(session, null);
                Assert.IsFalse(session.OcgEventsPending);
                var callbacks = (List<Action>)typeof(scr_UpdateHandler).GetField("eventCallbacks", SugarInstanceFields)
                    .GetValue(scr_UpdateHandler.current);
                foreach (var callback in callbacks) callback();
                Assert.AreEqual(ViewMode.View_Logs, cm.CurrentViewMode);
                Assert.IsNull(owner.Stats.FindStatusByExactID("chara_status_aphrodisiac"));
                session.ocgHost = null;
                aphrodisiacSeverity = target.Stats.FindStatusByExactID("chara_status_aphrodisiac")?.Severity ?? 0f;
                started = aphrodisiacSeverity > 0;
                completed = 0;
                return cm.Logs.Skip(before).OfType<Message_Text>().SelectMany(m => m.Messages).SelectMany(m => m.Iterate()).ToList();
            }
            var lines = new List<string>();
            int done = 0;
            started = EraDuelEvents.TryStartTrigger(actors[0], scopes, values, () => done++, lines.Add);
            completed = done;
            var status = target.Stats.FindStatusByExactID("chara_status_aphrodisiac");
            aphrodisiacSeverity = status?.Severity ?? 0f;
            return lines;
        }
        finally
        {
            scr_UpdateHandler.current = update;
            scr_System_CampaignManager.current = campaign;
            scr_System_Serializer.current = serializer;
            scr_System_CentralControl.current = control;
            scr_System_Time.current = time;
            dictionary.SetValue(null, oldDictionary);
            cache.SetValue(null, oldCache);
            foreach (var actor in actors.Values) UnityEngine.Object.DestroyImmediate(actor);
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    [TestCase("zh-cn", true, "Ecclesia获得了1个快乐指示物。")]
    [TestCase("en-us", true, "Ecclesia gained 1 Happy Counter.")]
    [TestCase("en-us", false, "Ecclesia gained 1 Happy Counter.")]
    public static void DuelistGainFollowsEligibleCue(string language, bool defined, string gain)
    {
        OcgSealedToysChecks.Init();
        var lines = DispatchSugarRushEvent(79680, "sugar_drug", language, defined,
            out var loc, out _, out _, out float severity, throughSession: true);
        Assert.AreEqual(defined ? 100f : 0f, severity);
        string cue = loc["ed_79680_sugar_drug_L146"].Replace("$receiver.firstname$", "Ecclesia");
        Assert.AreEqual(defined ? 1 : 0, lines.Count(line => line.Contains(cue)), string.Join("\n", lines));
        Assert.AreEqual(1, lines.Count(line => line == gain));
        Assert.AreEqual(gain, lines.Last());
    }

    [TestCase(79680, 146, "zh-cn")]
    [TestCase(79680, 146, "en-us")]
    [TestCase(79681, 144, "zh-cn")]
    [TestCase(79681, 144, "en-us")]
    [TestCase(79682, 151, "zh-cn")]
    [TestCase(79682, 151, "en-us")]
    [TestCase(99680, 146, "zh-cn")]
    [TestCase(99680, 146, "en-us")]
    [TestCase(99681, 140, "zh-cn")]
    [TestCase(99681, 140, "en-us")]
    [TestCase(99682, 149, "zh-cn")]
    [TestCase(99682, 149, "en-us")]
    public static void SugarDrugCueMatchesSourceAndCommitsAphrodisiacWithoutCounterReadout(
        int card, int sourceLine, string language)
    {
        var lines = DispatchSugarRushEvent(card, "sugar_drug", language, true,
            out var loc, out bool started, out int completed, out float severity);

        Assert.IsTrue(started, $"Card {card} sugar_drug should start");
        Assert.AreEqual(1, completed, $"Card {card} sugar_drug should complete");
        string expected = loc[$"ed_{card}_sugar_drug_L{sourceLine}"].Replace("$receiver.firstname$", "Ecclesia");
        CollectionAssert.AreEqual(new[] { expected }, lines, $"Card {card} ({language})");
        Assert.IsFalse(expected.Contains("3"), "Must not invent a counter readout");
        if (language == "zh-cn")
            Assert.IsFalse(System.Text.RegularExpressions.Regex.IsMatch(expected, @"[\u3041-\u3096\u30a1-\u30fa]"), "Zero kana in zh-cn");
        Assert.GreaterOrEqual(severity, 100f, $"Card {card} sugar_drug should commit aphrodisiac");
    }

    [TestCase(79680)]
    [TestCase(79681)]
    [TestCase(79682)]
    [TestCase(99680)]
    [TestCase(99681)]
    [TestCase(99682)]
    public static void SugarDrugSkipsGeneratedTargetWithoutNarrationOrStatus(int card)
    {
        var lines = DispatchSugarRushEvent(card, "sugar_drug", "en-us", false,
            out _, out bool started, out int completed, out float severity);

        Assert.IsFalse(started, $"Card {card} should skip generated target");
        Assert.AreEqual(0, completed);
        Assert.IsEmpty(lines);
        Assert.AreEqual(0f, severity, "Skipped target must not receive aphrodisiac");
    }

    [TestCase(79680, "sugar_control", 172, "zh-cn")]
    [TestCase(79680, "sugar_control", 172, "en-us")]
    [TestCase(79682, "sugar_defense", 177, "zh-cn")]
    [TestCase(79682, "sugar_defense", 177, "en-us")]
    [TestCase(99680, "sugar_nomaterial", 172, "zh-cn")]
    [TestCase(99680, "sugar_nomaterial", 172, "en-us")]
    [TestCase(99682, "sugar_noattack", 176, "zh-cn")]
    [TestCase(99682, "sugar_noattack", 176, "en-us")]
    public static void SugarPostEffectClosingCueMatchesSourceWithoutExtraStatus(
        int card, string trigger, int sourceLine, string language)
    {
        var lines = DispatchSugarRushEvent(card, trigger, language, true,
            out var loc, out bool started, out int completed, out float severity);

        Assert.IsTrue(started, $"Card {card} {trigger} should start");
        Assert.AreEqual(1, completed, $"Card {card} {trigger} should complete");
        string expected = loc[$"ed_{card}_{trigger}_L{sourceLine}"];
        CollectionAssert.AreEqual(new[] { expected }, lines, $"Card {card} {trigger} ({language})");
        if (card == 79680) Assert.IsTrue(expected.Contains("\n"), "79680 L172-173 preserves both PRINTL lines");
        if (language == "zh-cn")
            Assert.IsFalse(System.Text.RegularExpressions.Regex.IsMatch(expected, @"[\u3041-\u3096\u30a1-\u30fa]"), "Zero kana in zh-cn");
        Assert.AreEqual(0f, severity, "Post-effect closing cue must not apply aphrodisiac");
    }

    [Test] public static void ChocolateEmitsControlCueAfterSteal()
    {
        var p = OcgSealedToysChecks.Play("h(79680) d(79684) local c=m(39607,0,1) c:EnableCounterPermit(0x1e08) c:AddCounter(0x1e08,1)",
            79680, monster: true, notice: "duel:79680:sugar_control", target: 39607, intensity: 0);
        Assert.AreEqual(39607u, p[0].MZone[0].Code);
    }

    [Test] public static void ButterCookieEmitsDefenseCue()
    {
        var p = OcgSealedToysChecks.Play("h(79682) x(59680) m(39607,0,1)",
            79682, monster: true, notice: "duel:79682:sugar_defense", target: 39607, intensity: 0);
        Assert.AreEqual(59680u, p[0].MZone[0].Code);
    }

    [Test] public static void CraftColaEmitsNoMaterialCue()
    {
        var p = OcgSealedToysChecks.Play("Debug.AddCard(99680,0,0,LOCATION_SZONE,0,POS_FACEDOWN) x(59680) m(39607,0,1)",
            99680, monster: true, notice: "duel:99680:sugar_nomaterial", target: 39607, intensity: 0);
        Assert.AreEqual(59680u, p[0].MZone[0].Code);
    }

    [Test] public static void IceCreamEmitsNoAttackCue()
    {
        var p = OcgSealedToysChecks.Play("Debug.AddCard(99682,0,0,LOCATION_SZONE,0,POS_FACEDOWN) x(59680) m(39607,0,1)",
            99682, monster: true, notice: "duel:99682:sugar_noattack", target: 39607, intensity: 0);
        Assert.AreEqual(59680u, p[0].MZone[0].Code);
    }
}
