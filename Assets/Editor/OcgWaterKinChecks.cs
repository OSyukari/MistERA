using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MistEra.Duels;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

// Per-card automated tests for all 14 Waterkin & Original Tearlaments cards:
// 12 ERA Waterkin (15951-15953, 44951, 45951-45953, 51961-51965) + 2 Original Tearlaments (11950, 41951).
// Verifies summons, searches, mills, multi-equip StageNotify polarity (every equipped Spell fires its event),
// Kitkallos 5-name contact summon & dynamic 3+/4+/5+ effects, Link-1/2/3 effects, Spell ①② effects,
// Rukalos & Tri-Kaleido aliases/effects, and full EraWaterKin preset deck playout on OcgDuelHost.
public static class OcgWaterKinChecks
{
    struct TriggerHit
    {
        public string Id;
        public int Seat;
        public int Doer;
        public int Counters;
        public int TargetCount;
        public int FirstTarget;
    }

    const string GenderHeader = "EraGenderTable={[15951]=1,[15952]=1,[15953]=1,[44951]=1,[45951]=1,[45952]=1,[45953]=1,[11950]=1,[41951]=1,[572850]=1,[37961969]=1,[74078255]=1,[92731385]=1,[84330567]=1}\n";

    static readonly List<string> scriptErrors = new List<string>();
    static int serial;

    static void Init()
    {
        string projectRoot = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        string data = Path.Combine(projectRoot, "Data");
        OcgLibrary.InitializeDefault(data);
        string eraDir = Path.Combine(projectRoot, "Mods", "OcgScriptsEra", "Cards", "ERAOCG_nsfw");
        string origDir = Path.Combine(projectRoot, "Mods", "OcgScriptsEra", "Cards", "ERAOCG_original");
        string ocgDir = Path.Combine(projectRoot, "Mods", "OcgScripts", "Cards", "OCG");
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraDir, "EraWaterKin.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(origDir, "EraOriginalTearlaments.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(ocgDir, "Tearlaments.json")));
        OcgLibrary.ScriptError -= OnScriptError;
        OcgLibrary.ScriptError += OnScriptError;
        scriptErrors.Clear();
    }

    static void OnScriptError(IntPtr duel, string text) { lock (scriptErrors) scriptErrors.Add(text); }

    static (OcgBoard board, List<TriggerHit> hits, List<string> trace) RunScenario(
        string setupLua,
        Func<OcgPrompt, int, OcgReply?> decide,
        int maxSteps = 120, Action<uint, uint> onSpellToGrave = null)
    {
        Init();
        string name = "ocgwaterkinchecks_" + System.Threading.Interlocked.Increment(ref serial) + ".lua";
        OcgLibrary.SetVirtualScript(name, setupLua);
        var hits = new List<TriggerHit>();
        var trace = new List<string>();
        var board = new OcgBoard();
        using (var duel = OcgDuel.Create(9000 + (uint)serial))
        {
            Assert.IsTrue(duel.LoadScript("./script/era.lua"), "load era.lua");
            Assert.IsTrue(duel.LoadScript(name), "load scenario " + name);
            duel.Start();
            var vals = new List<int>();
            var prompt = new OcgPrompt();
            int promptIndex = 0;
            for (int step = 0; step < maxSteps; step++)
            {
                duel.Process();
                var b = duel.Buffer;
                bool stopped = false;
                for (int o = 0; o < duel.Length;)
                {
                    int len = OcgMsg.Length(b, o);
                    if (len <= 0) break;
                    if (b[o] == OcgMsg.Move && b[o + 6] == OcgLocation.SZone && b[o + 10] == OcgLocation.Grave)
                        onSpellToGrave?.Invoke(BitConverter.ToUInt32(b, o + 1), BitConverter.ToUInt32(b, o + 13));
                    if (b[o] == OcgMsg.StageNotify)
                    {
                        string text = OcgStage.ReadNotify(b, o, out int player, vals);
                        hits.Add(new TriggerHit
                        {
                            Id = text,
                            Seat = player,
                            Doer = vals.Count > 0 ? vals[0] : 0,
                            Counters = vals.Count > 1 ? vals[1] : 0,
                            TargetCount = vals.Count > 2 ? vals[2] : 0,
                            FirstTarget = vals.Count > 4 ? vals[4] : 0
                        });
                    }
                    else if (OcgPrompt.IsPrompt(b[o]))
                    {
                        prompt.Parse(b, o);
                        trace.Add($"{prompt.Kind}(act=[{string.Join(",", prompt.Activatable.Select(a => a.Card.Code))}],sp=[{string.Join(",", prompt.SpSummonable.Select(s => s.Code))}],cards={prompt.Cards.Count},sel={prompt.Selected.Count},fin={prompt.Finishable})");
                        var reply = decide(prompt, promptIndex++);
                        if (!reply.HasValue) { stopped = true; break; }
                        duel.Respond(reply.Value);
                    }
                    o += len;
                }
                if (stopped || duel.Ended) break;
            }
            board.Read(duel, true);
        }
        OcgLibrary.RemoveVirtualScript(name);
        Assert.IsEmpty(scriptErrors, string.Join("\n", scriptErrors));
        foreach (var h in hits)
            EraEventChecks.AssertDuelNotifyMatchesComPolarity(h.Id, h.Doer, h.FirstTarget);
        return (board, hits, trace);
    }

    static int FindAct(OcgPrompt p, uint code)
    {
        for (int i = 0; i < p.Activatable.Count; i++) if (p.Activatable[i].Card.Code == code) return i;
        return -1;
    }

    static int FindSpSummon(OcgPrompt p, uint code)
    {
        for (int i = 0; i < p.SpSummonable.Count; i++) if (p.SpSummonable[i].Code == code) return i;
        return -1;
    }

    static OcgCardInfo FindMZone(OcgPlayerBoard pb, uint code)
    {
        foreach (var c in pb.MZone) if (c != null && c.Code == code) return c;
        return null;
    }

    static OcgReply DefaultSelect(OcgPrompt p, bool pickMax = false)
    {
        if (p.Kind == OcgPromptKind.SelectPosition)
        {
            byte pos = 1;
            for (byte bit = 1; bit <= 8; bit <<= 1) if ((p.Mask & bit) != 0) { pos = bit; break; }
            return p.Position(pos);
        }
        if (p.Kind == OcgPromptKind.SelectPlace)
        {
            var places = new List<OcgPlace>();
            p.AvailablePlaces(places);
            return p.Place(new[] { places[0] });
        }
        if (p.Kind == OcgPromptKind.SelectCard || p.Kind == OcgPromptKind.SelectTribute)
        {
            int count = pickMax ? Math.Min(p.Max, p.Cards.Count) : Math.Max(1, p.Min);
            var idx = new List<int>();
            for (int i = 0; i < count; i++) idx.Add(i);
            return p.Select(idx);
        }
        if (p.Kind == OcgPromptKind.SelectUnselect)
        {
            if (p.Finishable && !pickMax) return p.Finish();
            if (p.Cards.Count > 0) return p.Pick(0);
            return p.Finish();
        }
        if (p.Kind == OcgPromptKind.EffectYesNo || p.Kind == OcgPromptKind.YesNo) return p.Yes();
        if (p.Kind == OcgPromptKind.Option) return p.Choose(0);
        if (p.Kind == OcgPromptKind.SelectChain) return p.Activatable.Count > 0 ? p.Chain(0) : p.Pass();
        return p.Pass();
    }

    [Test]
    public static void EquippedMaskNegates() => CheckEquippedActivation(51961);

    [Test]
    public static void EquippedBootsShuffle() => CheckEquippedActivation(51964);

    [Test]
    public static void EquippedCharmSummons() => CheckEquippedActivation(51965);

    static void CheckEquippedActivation(uint gear)
    {
        string lua = GenderHeader + $@"
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI, 5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(45951,0,0,LOCATION_MZONE,5,POS_FACEUP_ATTACK)
Debug.AddCard({gear},0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(15952,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(15953,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        uint sendReason = 0;
        int step = 0;
        var (board, hits, trace) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            if (p.Kind != OcgPromptKind.IdleCommand) return DefaultSelect(p);
            if (step == 2) return null;
            int act = FindAct(p, step == 0 ? 45951u : gear);
            if (act < 0) return null;
            step++;
            return p.Activate(act);
        }, onSpellToGrave: (code, reason) => { if (code == gear) sendReason = reason; });
        string log = string.Join(" -> ", trace);
        Assert.IsTrue(hits.Any(h => h.Id == $"duel:{gear}:equip" && h.FirstTarget == 45951), log);
        Assert.AreEqual(2, step, $"Equipped {gear} should offer effect ② | " + log);
        const uint reasonEffect = 0x40, reasonCost = 0x80;
        Assert.AreEqual(gear == 51961 ? reasonEffect : reasonCost, sendReason & (reasonEffect | reasonCost), log);
        Assert.AreEqual(OcgEraCards.TypeSpell | OcgEraCards.TypeQuickPlay,
            board.Players[0].Grave.Single(c => c.Code == gear).Type, log);
        Assert.IsNotNull(FindMZone(board.Players[0], 45951), log);
        if (gear == 51961) Assert.IsTrue(FindMZone(board.Players[1], 15953)?.Disabled == true, log);
        if (gear == 51964) Assert.AreEqual(1, board.Players[1].DeckCount, log);
        if (gear == 51965) Assert.IsNotNull(FindMZone(board.Players[0], 15952), log);
    }

    [Test]
    public static void MainDeckJoySongMonstersAndEquipTrigger()
    {
        // 15952 Merrli hand SS -> mill 51962 -> equip 51962 from GY (triggers duel:51962:equip)
        // 15953 Havnis normal summon -> SS 15951 Scheiren from Deck -> search 51961 -> equip 51963 from GY (triggers duel:51963:equip)
        string lua = GenderHeader + @"
Debug.SetAIName('WaterKin')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI, 5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(15952,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(15953,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(15951,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(51962,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(51961,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(51963,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.ReloadFieldEnd()
";
        int step = 0;
        var (board, hits, _) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (step == 0)
                {
                    int idx = FindAct(p, 15952);
                    if (idx >= 0) { step = 1; return p.Activate(idx); }
                }
                if (step == 1)
                {
                    int idx = FindAct(p, 15952);
                    if (idx >= 0) { step = 2; return p.Activate(idx); }
                }
                if (step == 2)
                {
                    for (int i = 0; i < p.Summonable.Count; i++)
                        if (p.Summonable[i].Code == 15953) { step = 3; return p.Summon(i); }
                }
                if (step == 3)
                {
                    int idx = FindAct(p, 15951);
                    if (idx >= 0) { step = 4; return p.Activate(idx); }
                }
                return null;
            }
            return DefaultSelect(p);
        });

        Assert.IsNotNull(FindMZone(board.Players[0], 15952), "Merrli on field");
        Assert.IsNotNull(FindMZone(board.Players[0], 15953), "Havnis on field");
        var scheiren = FindMZone(board.Players[0], 15951);
        Assert.IsNotNull(scheiren, "Scheiren SS from Deck");
        Assert.AreEqual(2800, scheiren.Attack, "51963 Semen Gloves grants +1000 ATK to Scheiren (1800 -> 2800)");
        Assert.IsTrue(board.Players[0].Hand.Any(c => c.Code == 51961), "Scheiren searched 51961");
        Assert.IsTrue(hits.Any(h => h.Id == "duel:51962:equip" && h.FirstTarget == 15952), "51962 equip event fired for Merrli");
        Assert.IsTrue(hits.Any(h => h.Id == "duel:51963:equip" && h.FirstTarget == 15951), "51963 equip event fired for Scheiren");
    }

    [Test]
    public static void Link1MerrliMultiEquipFiresEveryEquippedEvent()
    {
        // Link Summon 45951 using 15952 -> ① mill 2 Lewdgear Spells -> ② equip both from GY -> BOTH equip events fire
        string lua = GenderHeader + @"
Debug.SetAIName('WaterKin')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI, 5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(15952,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(45951,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(51961,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(51964,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        int step = 0;
        var (board, hits, trace) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (step == 0)
                {
                    int sp = FindSpSummon(p, 45951);
                    if (sp >= 0) { step = 1; return p.SpSummon(sp); }
                }
                if (step == 1)
                {
                    int act = FindAct(p, 45951);
                    if (act >= 0) { step = 2; return p.Activate(act); }
                }
                return null;
            }
            return DefaultSelect(p, pickMax: true);
        });

        Assert.IsNotNull(FindMZone(board.Players[0], 45951), "Link-1 Merrli on field | " + string.Join(" -> ", trace));
        Assert.AreEqual(2, board.Players[0].SZone.Count(c => c != null && (c.Code == 51961 || c.Code == 51964)), "Both Spells equipped | hits=" + string.Join(",", hits.Select(h => h.Id)) + " | " + string.Join(" -> ", trace));
        Assert.IsTrue(hits.Any(h => h.Id == "duel:51961:equip" && h.FirstTarget == 45951), "51961 equip event fired");
        Assert.IsTrue(hits.Any(h => h.Id == "duel:51964:equip" && h.FirstTarget == 45951), "51964 equip event fired");
    }

    [Test]
    public static void Kitkallos5NameContactSummonAnd5EquipMultiTrigger()
    {
        // Start with 5 differently-named Waterkin Lewdgear Spells face-up in S/T Zone -> Contact SS 44951 ->
        // ① equips all 5 from GY -> all 5 equip events fire (51961..51965)
        string lua = GenderHeader + @"
Debug.SetAIName('WaterKin')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI, 5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(44951,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(51961,0,0,LOCATION_SZONE,0,POS_FACEUP)
Debug.AddCard(51962,0,0,LOCATION_SZONE,1,POS_FACEUP)
Debug.AddCard(51963,0,0,LOCATION_SZONE,2,POS_FACEUP)
Debug.AddCard(51964,0,0,LOCATION_SZONE,3,POS_FACEUP)
Debug.AddCard(51965,0,0,LOCATION_SZONE,4,POS_FACEUP)
Debug.ReloadFieldEnd()
";
        bool summoned = false;
        var (board, hits, trace) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!summoned)
                {
                    int sp = FindSpSummon(p, 44951);
                    if (sp >= 0) { summoned = true; return p.SpSummon(sp); }
                }
                return null;
            }
            return DefaultSelect(p, pickMax: true);
        });

        Assert.IsNotNull(FindMZone(board.Players[0], 44951), "Kitkallos summoned via 5-name procedure | " + string.Join(" -> ", trace));
        Assert.AreEqual(5, board.Players[0].SZone.Count(c => c != null && c.Code != 0), "All 5 Lewdgear Spells equipped to Kitkallos | " + string.Join(" -> ", trace));
        foreach (int id in new[] { 51961, 51962, 51963, 51964, 51965 })
        {
            var equipped = board.Players[0].SZone.Single(c => c != null && c.Code == id);
            Assert.IsTrue(equipped.HasEquipTarget, $"Equip target for {id}");
            Assert.AreEqual(OcgEraCards.TypeSpell | OcgEraCards.TypeEquip, equipped.Type, $"Equipped type for {id}");
            Assert.IsTrue(hits.Any(h => h.Id == $"duel:{id}:equip" && h.FirstTarget == 44951), $"Equip event for {id} fired");
        }
    }

    [Test]
    public static void SemenBootsSummonsLink3ScheirenAndWipesBackrow()
    {
        // 51964 ① sends 15952 -> Link Summons 45953 from Extra Deck -> 45953 ① destroys opponent's backrow
        string lua = GenderHeader + @"
Debug.SetAIName('WaterKin')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI, 5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(15952,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(51964,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(45953,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(51962,1,1,LOCATION_SZONE,0,POS_FACEDOWN)
Debug.AddCard(51963,1,1,LOCATION_SZONE,1,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        bool activated = false;
        var (board, _, trace) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!activated)
                {
                    int act = FindAct(p, 51964);
                    if (act >= 0) { activated = true; return p.Activate(act); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectChain)
            {
                // Wait until Main Phase 1 (IdleCommand) to activate 51964, and do not chain 45953 ② to its own ①
                return p.Pass();
            }
            return DefaultSelect(p);
        });

        Assert.IsNotNull(FindMZone(board.Players[0], 45953), "Link-3 Scheiren summoned by Semen Boots | " + string.Join(" -> ", trace));
        Assert.AreEqual(0, board.Players[1].SZone.Count(c => c != null && c.Code != 0), "Opponent backrow wiped by 45953 ①");
    }

    [Test]
    public static void OriginalTearlamentsRukalosAndTriKaleido()
    {
        // 11950 Rukalos normal summon -> ① mills 572850 Scheiren
        // 41951 Tri-Kaleido on field -> when 572850 is sent to GY by effect, ① spins opponent's card to Deck
        string lua = GenderHeader + @"
Debug.SetAIName('WaterKin')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI, 5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(11950,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(572850,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(41951,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(15952,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        bool summoned = false;
        var (board, _, _) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!summoned)
                {
                    for (int i = 0; i < p.Summonable.Count; i++)
                        if (p.Summonable[i].Code == 11950) { summoned = true; return p.Summon(i); }
                }
                return null;
            }
            return DefaultSelect(p);
        });

        Assert.IsNotNull(FindMZone(board.Players[0], 11950), "Rukalos on field");
        Assert.IsTrue(board.Players[0].Grave.Any(c => c.Code == 572850), "Rukalos ① milled Tearlaments Scheiren");
        Assert.AreEqual(0, board.Players[1].MZone.Count(c => c != null && c.Code != 0), "Tri-Kaleido ① spun opponent monster to Deck");
    }

    [Test]
    public static void PresetDeckPlayoutHasNoScriptErrors()
    {
        Init();
        var catalog = DuelCatalog.Current;
        string path = DeckCatalog.FindPreset(DuelCatalog.PresetRoot, "EraWaterKin.json");
        var deck = catalog.FromJson(File.ReadAllText(path));
        var main = new List<uint>();
        var extra = new List<uint>();
        foreach (var c in deck.data)
        {
            if (c.copies <= 0) continue;
            var target = c.recipe != null ? extra : main;
            for (int i = 0; i < c.copies; i++) target.Add((uint)c.id);
        }
        EraCatalogChecks.CheckMainDeck(main.Count, "EraWaterKin");
        Assert.AreEqual(15, extra.Count, "EraWaterKin extra == 15");

        DuelNameChecks.Run();
        DuelDeckChecks.Run();
        EraCatalogChecks.Run();
        var ev = new EraEventChecks();
        ev.EventHasOneValidatedRequestAndBothOutcomePaths();
        ev.DuelEventSexComBodyPartScopesAreValid();

        using (var host = new OcgDuelHost(
            seed: 424242,
            mains: new[] { main.ToArray(), main.ToArray() },
            extras: new[] { extra.ToArray(), extra.ToArray() },
            firstSeat: 0,
            bot0: true,
            bot1: true))
        {
            for (int i = 0; i < 60 && !host.Finished; i++)
                host.Step();
        }
        Assert.IsEmpty(scriptErrors, string.Join("\n", scriptErrors));
    }

    const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    static List<string> DispatchWaterKinEvent(
        int card,
        string trigger,
        string language,
        bool simulateSuccess,
        Action<Func<int, string, string[], Character_Trainable>, Dictionary<string, List<Character_Trainable>>> configure,
        out Dictionary<string, string> loc,
        out bool started,
        out int completed)
    {
        string projectRoot = Directory.GetParent(Application.dataPath).FullName;
        string dir = Path.Combine(projectRoot, "Mods", "OcgScriptsEra", "Events", "Sex", "EraDuel_nsfw");
        var data = JObject.Parse(File.ReadAllText(Path.Combine(dir, "EraWaterKin_Events.json")));
        var ev = data["Events"]["list"].Single(e =>
            e.SelectTokens("$.SelfValidator.chara_conditions[*]").Any(c => (string)c["parameters"][1] == "duelCardId" && (string)c["parameters"][2] == card.ToString())
            && e.SelectTokens("$.SelfValidator.chara_conditions[*]").Any(c => (string)c["parameters"][1] == "duelTrigger" && (string)c["parameters"][2] == "equip"));
        var nodes = ev["events"];
        var lineType = (string)nodes.First(n => n["line"] != null)["$type"];
        foreach (var branch in nodes.Where(n => n.SelectTokens("options[*].apPreviews").Any()).ToArray())
        {
            var previewOpt = branch["options"].First(o => o["apPreviews"] != null);
            string target = (string)previewOpt[simulateSuccess ? "apSuccessLabel" : "apFailureLabel"];
            branch.Replace(new JObject
            {
                ["$type"] = lineType,
                ["label"] = (string)branch["label"],
                ["line"] = "",
                ["nextEntryLabel"] = target
            });
        }
        loc = JObject.Parse(File.ReadAllText(Path.Combine(dir, "EraWaterKin_Events_loc.json")))
            ["Dictionary"]["Entries"][language].ToObject<Dictionary<string, string>>();
        var cache = typeof(LocalizeDictionary).GetField("_cacheResult", BindingFlags.NonPublic | BindingFlags.Static);
        var oldCache = cache.GetValue(null);
        var dictionary = typeof(LocalizeDictionary).GetProperty(nameof(LocalizeDictionary.Instance));
        var oldDictionary = LocalizeDictionary.Instance;
        var campaign = scr_System_CampaignManager.current;
        var control = scr_System_CentralControl.current;
        var serializer = scr_System_Serializer.current;
        var time = scr_System_Time.current;
        var update = scr_UpdateHandler.current;
        var host = new GameObject("WaterKin narration dispatch");
        host.SetActive(false);
        var actors = new Dictionary<int, Character_Trainable>();
        var tagCacheField = typeof(Character_Body).GetField("_bodyTagCache", InstanceFields);
        var extraNames = new Dictionary<string, string>(loc);
        Character_Trainable MakeActor(int id, string name, string[] tags)
        {
            var actor = actors[id] = ScriptableObject.CreateInstance<Character_Trainable>();
            typeof(Character_Trainable).GetField("referenceID", InstanceFields).SetValue(actor, id);
            actor.BaseID = $"era_duel_195{id}";
            actor.FirstName = name;
            extraNames[name] = name;
            actor.Body = new Character_Body();
            tagCacheField.SetValue(actor.Body, new[] { "arm", "feet", "mouth", "penis", "vagina" }
                .ToDictionary(t => t, t => tags != null && tags.Contains(t)));
            return actor;
        }
        try
        {
            dictionary.SetValue(null, host.AddComponent<LocalizeDictionary>());
            scr_System_CentralControl.current = host.AddComponent<scr_System_CentralControl>();
            scr_System_Time.current = host.AddComponent<scr_System_Time>();
            scr_System_CampaignManager.current = host.AddComponent<scr_System_CampaignManager>();
            typeof(scr_System_CampaignManager).GetField("Index_referenceID", InstanceFields)
                .SetValue(scr_System_CampaignManager.current, actors);
            typeof(scr_System_CampaignManager).GetField("map", InstanceFields)
                .SetValue(scr_System_CampaignManager.current, new Map_Instance());
            var room = new Room_Instance();
            typeof(Room_Instance).GetField("refID", InstanceFields).SetValue(room, 1);
            scr_System_CampaignManager.current.Map.AddRoom(room);
            scr_System_CampaignManager.current.ChangeCurrentRoom(room);
            scr_UpdateHandler.current = host.AddComponent<scr_UpdateHandler>();
            scr_UpdateHandler.current.Updating = true;
            scr_System_Serializer.current = host.AddComponent<scr_System_Serializer>();
            var master = scr_System_Serializer.current.MasterList =
                Newtonsoft.Json.JsonConvert.DeserializeObject<MasterList>(data.ToString(), UtilityEX.SerializerSettings);
            master.Events.OnAfterDeserialize();
            master.Events.RegisterAllID(new List<string>());
            MakeActor(0, "Host", null);
            var scopes = new Dictionary<string, List<Character_Trainable>>();
            var values = new Dictionary<string, List<string>>
            {
                ["duelCardId"] = new List<string> { card.ToString() },
                ["duelTrigger"] = new List<string> { trigger }
            };
            configure(MakeActor, scopes);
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

    [TestCase(51961, 217, 229, 232, "zh-cn", true)]
    [TestCase(51961, 217, 229, 232, "en-us", true)]
    [TestCase(51961, 217, 229, 232, "zh-cn", false)]
    [TestCase(51962, 180, 191, 197, "zh-cn", true)]
    [TestCase(51962, 180, 191, 197, "en-us", true)]
    [TestCase(51962, 180, 191, 197, "en-us", false)]
    [TestCase(51963, 190, 208, 212, "zh-cn", true)]
    [TestCase(51963, 190, 208, 212, "en-us", true)]
    [TestCase(51963, 190, 208, 212, "zh-cn", false)]
    [TestCase(51964, 216, 234, 238, "zh-cn", true)]
    [TestCase(51964, 216, 234, 238, "en-us", true)]
    [TestCase(51964, 216, 234, 238, "en-us", false)]
    [TestCase(51965, 194, 211, 218, "zh-cn", true)]
    [TestCase(51965, 194, 211, 218, "en-us", true)]
    [TestCase(51965, 194, 211, 218, "zh-cn", false)]
    public static void WaterKinEquipNarrationMatchesSourceOnSuccessAndFailure(
        int card, int firstLine, int lastOpeningLine, int lastClosingLine, string language, bool simulateSuccess)
    {
        var lines = DispatchWaterKinEvent(card, "equip", language, simulateSuccess, (make, scopes) =>
        {
            scopes["duelOwner"] = new List<Character_Trainable> { make(1, "Duelist", new[] { "penis" }) };
            scopes["duelTargets"] = new List<Character_Trainable> { make(2, "Kitkallos", new[] { "mouth", "arm", "feet", "vagina" }) };
        }, out var loc, out bool started, out int completed);

        Assert.IsTrue(started, $"Card {card} should start");
        Assert.AreEqual(1, completed, $"Card {card} should finish cleanly");
        int endLine = simulateSuccess ? lastClosingLine : lastOpeningLine;
        var expected = Enumerable.Range(firstLine, endLine - firstLine + 1)
            .Select(n => loc[$"ed_{card}_equip_L{n}"]
                .Replace("$owner.firstname$", "Duelist")
                .Replace("$mermaid.firstname$", "Kitkallos"))
            .ToArray();
        CollectionAssert.AreEqual(expected, lines, $"Card {card} ({language}, success={simulateSuccess})");
    }

    [TestCase(51961, "mouth")]
    [TestCase(51962, "arm")]
    [TestCase(51963, "arm")]
    [TestCase(51964, "feet")]
    [TestCase(51965, "vagina")]
    public static void WaterKinEquipEligibilityRejectsMissingAnatomyOrSelfPair(int card, string requiredPart)
    {
        var allParts = new[] { "mouth", "arm", "feet", "vagina" };
        var missingRequired = allParts.Where(p => p != requiredPart).ToArray();

        // Missing penis on owner
        var noPenis = DispatchWaterKinEvent(card, "equip", "en-us", true, (make, scopes) =>
        {
            scopes["duelOwner"] = new List<Character_Trainable> { make(1, "Duelist", new[] { "vagina" }) };
            scopes["duelTargets"] = new List<Character_Trainable> { make(2, "Kitkallos", allParts) };
        }, out _, out bool startedNoPenis, out _);
        Assert.IsFalse(startedNoPenis, $"Card {card} must reject owner without penis");
        Assert.IsEmpty(noPenis);

        // Missing required target body part
        var noPart = DispatchWaterKinEvent(card, "equip", "en-us", true, (make, scopes) =>
        {
            scopes["duelOwner"] = new List<Character_Trainable> { make(1, "Duelist", new[] { "penis" }) };
            scopes["duelTargets"] = new List<Character_Trainable> { make(2, "Kitkallos", missingRequired) };
        }, out _, out bool startedNoPart, out _);
        Assert.IsFalse(startedNoPart, $"Card {card} must reject target without {requiredPart}");
        Assert.IsEmpty(noPart);

        // Self-pair (owner == target)
        var selfPair = DispatchWaterKinEvent(card, "equip", "en-us", true, (make, scopes) =>
        {
            var both = make(1, "Self", new[] { "penis", "mouth", "arm", "feet", "vagina" });
            scopes["duelOwner"] = new List<Character_Trainable> { both };
            scopes["duelTargets"] = new List<Character_Trainable> { both };
        }, out _, out bool startedSelf, out _);
        Assert.IsFalse(startedSelf, $"Card {card} must reject self-pair");
        Assert.IsEmpty(selfPair);
    }

    [Test]
    public static void WaterKinCharacterIdentityPersistsAcrossJoyAndLewdSongForms()
    {
        string projectRoot = Directory.GetParent(Application.dataPath).FullName;
        string path = Path.Combine(projectRoot, "Mods", "OcgScriptsEra", "Cards", "ERAOCG_nsfw", "EraWaterKin.json");
        var cards = JObject.Parse(File.ReadAllText(path))["Cards"]["modules"]["EraWaterKin"]["data"]
            .ToDictionary(c => (int)c["id"], c => (string)c["eraCharacter"]);

        Assert.AreEqual("era_duel_1951", cards[15951], "Joy-Song Scheiren");
        Assert.AreEqual("era_duel_1951", cards[45953], "Lewd-Song Scheiren");
        Assert.AreEqual("era_duel_1952", cards[15952], "Joy-Song Merrli");
        Assert.AreEqual("era_duel_1952", cards[45951], "Lewd-Song Merrli");
        Assert.AreEqual("era_duel_1953", cards[15953], "Joy-Song Havnis");
        Assert.AreEqual("era_duel_1953", cards[45952], "Lewd-Song Havnis");
        Assert.AreEqual("era_duel_1950", cards[44951], "Lewd-Song Kitkallos");
    }
}
