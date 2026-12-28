using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using MistEra.Duels;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

// Automated EditMode tests for all 77 newly ported EraGeneric Lua scripts:
// - Verifies every script loads and initializes cleanly on ygopro-core with zero Lua errors.
// - Exercises representative Monster, Link, Spell, Trap, Persistent Effect Token (139614),
//   Time Stop + Release Button (99602/199602), Porno Toon World + Bookmarks (79671/179671),
//   Sexual Arena (79619), and Daruma Karma (99606) mechanics.
// - Verifies every emitted StageNotify trigger matches AP polarity via EraEventChecks.
public static class OcgEraGenericChecks
{
    [Test]
    public static void DuelFallbackTemplatePreservesTheDiagnosticInBothLanguages()
    {
        string path = Path.Combine(UnityEngine.Application.dataPath, "..", "Data", "Dictionary_UI", "dictionary_UI.json");
        var dictionary = JObject.Parse(File.ReadAllText(path))["Dictionary"].ToObject<Dictionary_Index>();
        const string notice = "[Unimplemented Duel AP] com_eraduel_arousal (A -> B)";
        foreach (string lang in dictionary.Languages)
        {
            dictionary.cachedLang = lang;
            string template = dictionary.QueryThenParse("event_apFailureLine");
            StringAssert.IsMatch(@"^<color=#([0-9a-fA-F]{2})\1\1>\$content\$</color>$", template);
            StringAssert.Contains(notice, template.Replace("$content$", notice));
        }
    }

    [Test]
    public static void DuelNotificationsStayWithOneSessionAcrossBoardHandoffs()
    {
        Init();
        uint[] deck = { 60303688, 68468459, 60303688, 68468459 };
        OcgDuelHost Create(uint seed) => new OcgDuelHost(seed, new[] { deck, deck },
            new[] { Array.Empty<uint>(), Array.Empty<uint>() }, 1, false, false, startHand: 1);
        using var first = Create(37);
        using var second = Create(38);
        var session = new DuelSession { ocgHost = first };
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var listeners = typeof(OcgDuelHost).GetField("StageNotified", flags);
        Action<string, int, int[]> Listener(OcgDuelHost host) =>
            (Action<string, int, int[]>)listeners.GetValue(host);
        // Hold the queue as if the previous event had opened a question.
        var busy = typeof(DuelSession).GetField("runningOcgEvent", flags);
        var pending = (System.Collections.ICollection)typeof(DuelSession)
            .GetField("waitingOcgEvents", flags).GetValue(session);
        busy.SetValue(session, true);
        var values = new[] { 39904, 0, 1, 1, 60303688 };
        Listener(first)("duel:0:arousal_set", 1, values);
        session.ocgHost = first;
        session.ocgHost = first;
        Assert.AreEqual(1, Listener(first).GetInvocationList().Length);
        Assert.AreSame(session, Listener(first).Target);
        Assert.AreEqual(1, pending.Count);
        Listener(first)("duel:39904:laser", 0, values);
        Assert.AreEqual(2, pending.Count);
        Listener(first)("duel:39904:laser", 0, values);
        Assert.AreEqual(3, pending.Count, "Independent identical notifications must survive");
        session.ocgHost = second;
        Assert.IsNull(Listener(first));
        Assert.IsNull(first.Duel.EraSource);
        Assert.AreEqual(0, pending.Count);
        Assert.IsFalse((bool)busy.GetValue(session));
        Assert.AreSame(session, Listener(second).Target);
        session.DetachDuel();
        Assert.IsNull(Listener(second));
        Assert.IsNull(second.Duel.EraSource);
    }

    [Test]
    public static void DuelNarrationUsesDeclaredActorNamesInBothLanguages()
    {
        string dir = Path.Combine(UnityEngine.Application.dataPath, "..", "Mods", "OcgScriptsEra",
            "Events", "Sex", "EraDuel_nsfw");
        var files = Directory.GetFiles(dir, "*_Events.json");
        Assert.IsNotEmpty(files);
        var actorName = new Regex(@"\$([a-zA-Z_]+)\.firstname\$");
        foreach (string file in files)
        {
            var entries = JObject.Parse(File.ReadAllText(Path.ChangeExtension(file, null) + "_loc.json"))["Dictionary"]["Entries"];
            foreach (var ev in JObject.Parse(File.ReadAllText(file))["Events"]["list"])
            {
                var actors = ev.SelectTokens("TargetValidators[*].refKeys[*]").Values<string>().ToHashSet();
                actors.Add("self");
                foreach (string key in ev.SelectTokens("events[*].line").Values<string>().Where(k => !string.IsNullOrEmpty(k)))
                foreach (string lang in new[] { "zh-cn", "en-us" })
                {
                    string line = (string)entries[lang][key];
                    string context = $"{file} {lang} {key}";
                    Assert.IsNotEmpty(line, context);
                    StringAssert.DoesNotMatch(@"\{[a-zA-Z_]+\}", line, context);
                    foreach (Match match in actorName.Matches(line))
                        Assert.IsTrue(actors.Contains(match.Groups[1].Value), $"{context} {match.Value}");
                }
            }
        }
    }

    struct TriggerHit
    {
        public string Id;
        public int Seat;
        public int Doer;
        public int Counters;
        public int TargetCount;
        public int FirstTarget;
        public (int Role, int Origin, int Copy, int State, int Code)[] Cards;
    }

    const string GenderHeader =
        "EraGenderTable={[60303688]=1,[68468459]=2,[14558127]=1,[39660]=1,[39599]=2,[39222]=3,[39490]=1,[39670]=1,[39613]=2,[39614]=3,[59880]=2,[59890]=1,[59891]=2,[59892]=3,[59920]=1}\n" +
        "EraDuelistCode={[0]=68468459,[1]=60303688}\n";

    static readonly int[] AllPortedIds =
    {
        39222, 39490, 39599, 39600, 39610, 39611, 39612, 39613, 39614, 139614,
        39660, 39669, 39670, 59539, 59880, 59890, 59891, 59892, 59920,
        79490, 79491, 79520, 79549, 79600, 79601, 79602, 79603, 79604, 79605,
        79606, 79607, 79608, 79609, 79610, 79611, 79612, 79613, 79614, 79615,
        79616, 79618, 79619, 79620, 79621, 79622, 79623, 79624, 79630, 79631,
        79637, 79650, 79655, 79667, 79668, 79669, 79670, 79671, 179671, 279671,
        379671, 79672, 79673,
        99586, 99600, 99601, 99602, 199602, 99603, 99604, 99605, 99606, 99607,
        99608, 99610, 99611, 99620, 99650
    };

    static readonly List<string> scriptErrors = new List<string>();
    static int serial;

    static void Init()
    {
        string projectRoot = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        string data = Path.Combine(projectRoot, "Data");
        OcgLibrary.InitializeDefault(data);
        string eraDir = Path.Combine(projectRoot, "Mods", "OcgScriptsEra", "Cards", "ERAOCG_nsfw");
        string ocgDir = Path.Combine(projectRoot, "Mods", "OcgScripts", "Cards", "OCG");
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraDir, "EraGeneric.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraDir, "EraCrossSupport.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraDir, "EraMindControl.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraDir, "EraGoblin.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraDir, "EraSlaveTokens.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(ocgDir, "Branded.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(ocgDir, "Toon.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(ocgDir, "TournamentPool.json")));
        OcgLibrary.ScriptError -= OnScriptError;
        OcgLibrary.ScriptError += OnScriptError;
        scriptErrors.Clear();
    }

    static void OnScriptError(IntPtr duel, string text) { lock (scriptErrors) scriptErrors.Add(text); }

    static (OcgBoard board, List<TriggerHit> hits, List<string> trace) RunScenario(
        string setupLua,
        Func<OcgPrompt, int, OcgReply?> decide,
        int maxSteps = 120)
    {
        Init();
        string name = "ocgerageneric_" + System.Threading.Interlocked.Increment(ref serial) + ".lua";
        OcgLibrary.SetVirtualScript(name, setupLua);
        var hits = new List<TriggerHit>();
        var trace = new List<string>();
        var board = new OcgBoard();
        using (var duel = OcgDuel.Create(9800 + (uint)serial))
        {
            Assert.IsTrue(duel.LoadScript("./script/era.lua"), "load era.lua");
            Assert.IsTrue(duel.LoadScript(name), "load scenario " + name + ": " + string.Join("; ", scriptErrors));
            duel.Start();
            var vals = new List<int>();
            var cards = new List<(int, int, int, int, int)>();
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
                    if (b[o] == OcgMsg.StageNotify)
                    {
                        string text = OcgStage.ReadNotify(b, o, out int player, vals);
                        if (text == "era:cards" || text == "era:cards+")
                        {
                            if (text == "era:cards") cards.Clear();
                            Assert.AreEqual(0, vals.Count % 5, "Incomplete card state");
                            for (int j = 0; j < vals.Count; j += 5)
                                cards.Add((vals[j], vals[j + 1], vals[j + 2], vals[j + 3], vals[j + 4]));
                            o += len;
                            continue;
                        }
                        hits.Add(new TriggerHit
                        {
                            Cards = cards.ToArray(),
                            Id = text,
                            Seat = player,
                            Doer = vals.Count > 0 ? vals[0] : 0,
                            Counters = vals.Count > 1 ? vals[1] : 0,
                            TargetCount = vals.Count > 2 ? vals[2] : 0,
                            FirstTarget = vals.Count > 4 ? vals[4] : 0
                        });
                        cards.Clear();
                    }
                    else if (OcgPrompt.IsPrompt(b[o]))
                    {
                        prompt.Parse(b, o);
                        trace.Add($"{prompt.Kind}(act=[{string.Join(",", prompt.Activatable.Select(a => a.Card.Code))}],cards={prompt.Cards.Count})");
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
        Assert.IsEmpty(scriptErrors, "Lua errors:\n" + string.Join("\n", scriptErrors));
        foreach (var h in hits)
            EraEventChecks.AssertDuelNotifyMatchesComPolarity(h.Id, h.Doer, h.FirstTarget);
        return (board, hits, trace);
    }

    [Test]
    public static void CopiedGenderFollowsSourceAtCreationAndLaterChangesStayLocal()
    {
        string lua = GenderHeader + @"
EraMasterPlayer=0
EraOpponentGenderTable={[60303688]=ERA_GENDER_MALE}
Debug.ReloadFieldBegin(DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local src=Debug.AddCard(60303688,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
local e=Effect.GlobalEffect()
e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
e:SetCode(EVENT_PHASE_START+PHASE_STANDBY)
e:SetOperation(function()
    assert(Era.Gender(src)==ERA_GENDER_MALE)
    local first=Era.CreateCardCopy(0,src:GetOriginalCode(),Era.CopyIdentity(src))
    Era.SetGender(src,src,ERA_GENDER_FUTANARI)
    local code,owner,gender=Era.CopyIdentity(src)
    Duel.SendtoGrave(src,REASON_RULE)
    assert(Era.Gender(src)==ERA_GENDER_MALE)
    local second=Era.CreateCardCopy(0,src:GetOriginalCode(),code,owner,gender)
    Duel.SendtoHand(Group.FromCards(first,second),0,REASON_EFFECT)
    assert(first:GetOwner()==0 and Era.OriginOwner(first)==1 and Era.OriginCode(first)==60303688)
    assert(Era.Gender(first)==ERA_GENDER_MALE and Era.Gender(second)==ERA_GENDER_FUTANARI)
    local token=Duel.CreateToken(0,159560)
    Era.SetStoredCharacter(token,token,Era.CopyIdentity(second))
    Duel.SpecialSummon(token,0,0,0,false,false,POS_FACEUP_DEFENSE)
    assert(token:IsLocation(LOCATION_MZONE) and Era.Gender(token)==ERA_GENDER_FUTANARI)
    local nested=Era.CreateCardCopy(1,token:GetOriginalCode(),Era.CopyIdentity(token))
    Era.SetGender(token,token,ERA_GENDER_FEMALE)
    assert(Era.Gender(token)==ERA_GENDER_FEMALE and Era.Gender(second)==ERA_GENDER_FUTANARI)
    assert(Era.Gender(nested)==ERA_GENDER_FUTANARI and Era.OriginCode(nested)==60303688)
    Era.SetOrigin(nested,60303688,0)
    assert(Era.Gender(nested)==ERA_GENDER_FEMALE)
    Stage.Notify('copy_identity_checked',0)
end)
Duel.RegisterEffect(e,0)
";
        var (_, hits, _) = RunScenario(lua, (p, i) =>
            p.Kind == OcgPromptKind.SelectPlace ? DefaultSelect(p) : (OcgReply?)null);
        Assert.AreEqual(1, hits.Count(h => h.Id == "copy_identity_checked"));
    }

    static int FindAct(OcgPrompt p, uint code)
    {
        for (int i = 0; i < p.Activatable.Count; i++) if (p.Activatable[i].Card.Code == code) return i;
        return -1;
    }

    static OcgReply DefaultSelect(OcgPrompt p, uint preferChainCode = 0)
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
            int count = Math.Max(1, p.Min);
            var idx = new List<int>();
            for (int i = 0; i < count; i++) idx.Add(i);
            return p.Select(idx);
        }
        if (p.Kind == OcgPromptKind.SelectUnselect)
        {
            if (p.Finishable) return p.Finish();
            if (p.Cards.Count > 0) return p.Pick(0);
            return p.Finish();
        }
        if (p.Kind == OcgPromptKind.EffectYesNo || p.Kind == OcgPromptKind.YesNo) return p.Yes();
        if (p.Kind == OcgPromptKind.Option) return p.Choose(0);
        if (p.Kind == OcgPromptKind.SelectChain)
        {
            if (preferChainCode != 0)
            {
                int idx = FindAct(p, preferChainCode);
                if (idx >= 0) return p.Chain(idx);
            }
            return p.Pass();
        }
        return p.Pass();
    }

    [Test]
    public static void DuelistMonsterRowsAreLocalAndReplayable()
    {
        Init();
        var tiers = new[] { "none", "tiny", "small", "average", "big", "huge" };
        var levels = new[] { 1, 1, 2, 3, 4, 6 };
        for (int i = 0; i < tiers.Length; i++)
            Assert.AreEqual((i * 500, levels[i]), DuelistCardStats.ForSize("trait_Size_P_" + tiers[i]));
        var edits = new CardOverrides { atk = 0 };
        Assert.AreEqual((0, 6), DuelistCardStats.Effective("trait_Size_P_huge", edits));
        edits.atk = null;
        edits.level = 12;
        Assert.AreEqual((500, 12), DuelistCardStats.Effective("trait_Size_P_tiny", edits));
        edits.atk = 3310;
        Assert.AreEqual((3310, 12), DuelistCardStats.Effective("trait_Size_P_average", edits));
        Assert.AreEqual((3310, 12), DuelistCardStats.Effective("trait_Size_P_huge", edits));
        Assert.IsTrue(OcgDuelHost.Supports(9990));
        var row = OcgEraCards.ToRow(new OcgCatalogCard { id = 9990, type = "Normal Monster",
            race = "Dragon", attribute = "WATER", atk = 2500, level = 6, def = 1840, tuner = true });
        var mains = new[] { new uint[] { 9990, 60303688 }, new uint[] { 60303688, 60303688 } };
        var extras = new[] { Array.Empty<uint>(), Array.Empty<uint>() };
        using var host = new OcgDuelHost(715, mains, extras, 1, false, false, startHand: 1,
            topCards: new[] { new uint[] { 9990 }, null }, duelistCodes: new[] { 9990, 0 },
            duelistRows: new[] { row, default }, duelistHasPenis: new[] { true, false });
        host.Step();
        Assert.IsNull(host.Error);
        var hand = host.Board.Players[host.SeatToCore(0)].Hand.Single();
        Assert.AreEqual(9990, hand.Code);
        Assert.AreEqual(2500, hand.Attack);
        Assert.AreEqual(1840, hand.Defense);
        Assert.AreEqual(OcgEraCards.TypeMonster | OcgEraCards.TypeNormal | OcgEraCards.TypeTuner, hand.Type);
        Assert.AreEqual(6, hand.Level);
        Assert.AreEqual(row.attribute, hand.Attribute);
        Assert.AreEqual(OcgEraCards.ExpandRace(row.race), hand.Race);
        Assert.AreEqual(0, hand.Type & OcgEraCards.TypeToken);
        Assert.IsTrue(OcgLibrary.TryGetCard(9990, out var template));
        Assert.AreEqual(0, template.atk);
        var save = Newtonsoft.Json.JsonConvert.DeserializeObject<OcgDuelSave>(
            Newtonsoft.Json.JsonConvert.SerializeObject(host.CreateSave()));
        using var restored = OcgDuelHost.Restore(save);
        Assert.IsFalse(restored.RestoreFailed, restored.Error);
        var restoredHand = restored.Board.Players[restored.SeatToCore(0)].Hand.Single();
        Assert.AreEqual(2500, restoredHand.Attack);
        Assert.AreEqual(hand.Defense, restoredHand.Defense);
        Assert.AreEqual(hand.Type, restoredHand.Type);
        Assert.AreEqual(hand.Level, restoredHand.Level);
        Assert.IsTrue(restored.DuelistHasPenis[0]);
    }

    [Test]
    public static void PortableMonsterRowsKeepEffectsAndIndependentStats()
    {
        Init();
        const int original = 14558127;
        var deck = DuelCatalog.Current.FromJson(@"{""main"":[
            {""id"":14558127,""copies"":1,""uuid"":""90957f18-1979-4001-b1b7-a0038a58e254"",
                ""overrides"":{""atk"":2750,""def"":0,""level"":8,""tuner"":false}},
            {""id"":14558127,""copies"":1,""uuid"":""5b8280bb-c725-4139-93f3-c7902e584ff0"",
                ""overrides"":{""atk"":350,""def"":9999,""level"":1}}],""extra"":[]}");
        var copies = deck.data.Where(c => c.copies > 0).OrderBy(c => c.atk).ToArray();
        Assert.AreEqual(2, copies.Length);
        Assert.IsTrue(OcgLibrary.TryGetCard(original, out var printed));
        Assert.AreNotEqual(0u, printed.type & OcgEraCards.TypeTuner);
        Assert.IsTrue(OcgLibrary.TryGetCard((uint)copies[0].id, out var first));
        Assert.IsTrue(OcgLibrary.TryGetCard((uint)copies[1].id, out var second));
        Assert.AreEqual((350, 9999, 1u, printed.type), (first.atk, first.def, first.level, first.type));
        Assert.AreEqual((2750, 0, 8u, printed.type & ~OcgEraCards.TypeTuner),
            (second.atk, second.def, second.level, second.type));
        Assert.IsTrue(OcgLibrary.TryGetCard(original, out var unchanged));
        Assert.AreEqual(printed, unchanged);
    }

    [Test]
    public static void Card79672RequiresAnEligibleDuelistAndUsesTheirAttack()
    {
        Init();
        var deck = DuelCatalog.Current.FromJson(@"{""main"":[{""id"":39490,""copies"":1,
            ""uuid"":""4861afda-e826-48cf-bdf4-ca253189035a"",""overrides"":{""attribute"":""WATER""}}],""extra"":[]}");
        var variant = deck.data.Single(c => c.copies > 0).id;
        var gender = OcgDuelHost.GenderTable(new[] { (uint)variant }, null);
        Assert.AreEqual(OcgEraCards.GenderFemale, gender[39490]);
        Assert.AreEqual(gender[39490], gender[variant]);
        Assert.IsTrue(OcgDuelHost.Supports((uint)variant));
        int manual = DuelistCardStats.Effective("trait_Size_P_small", new CardOverrides { atk = 3310 }).attack;
        foreach (var attack in new[] { -1, 0, 2500, manual })
        {
            string lua = "EraGenderTable={[39490]=" + gender[39490] + "}\nEraDuelistCode={[1]=100069}\n" +
                "EraDuelistAttack={" + (attack >= 0 ? "[1]=" + attack : "") + @"}
EraCardTable={[39490]=true,[79672]=true}
Debug.ReloadFieldBegin(0,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local c=Debug.AddCard(" + variant + @",0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(79672,1,1,LOCATION_SZONE,0,POS_FACEDOWN)
Debug.AddCard(60303688,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
local e=Effect.CreateEffect(c)
e:SetType(EFFECT_TYPE_IGNITION)
e:SetRange(LOCATION_MZONE)
e:SetOperation(function() Duel.Damage(1,500,REASON_EFFECT) end)
c:RegisterEffect(e)";
            bool used = false;
            var (board, hits, trace) = RunScenario(lua, (p, i) =>
            {
                if (p.Kind == OcgPromptKind.IdleCommand)
                {
                    int idx = FindAct(p, (uint)variant);
                    if (used || idx < 0) return null;
                    used = true;
                    return p.Activate(idx);
                }
                return DefaultSelect(p, 79672);
            });
            Assert.IsTrue(used, string.Join(", ", trace));
            Assert.AreEqual(8000 - Math.Max(0, attack), board.Players[0].LP);
            Assert.AreEqual(attack >= 0 ? 8000 : 7500, board.Players[1].LP, string.Join(", ", trace));
            Assert.AreEqual(attack >= 0, hits.Any(h => h.Id == "duel:79672:penetrate" && h.Counters == attack));
        }
    }

    [Test]
    public static void All77ScriptsLoadAndInitializeCleanly()
    {
        var sb = new System.Text.StringBuilder();
        sb.Append(GenderHeader);
        sb.Append("Debug.SetAIName('Bot')\n");
        sb.Append("Debug.ReloadFieldBegin(DUEL_SIMPLE_AI, 5)\n");
        sb.Append("Debug.SetPlayerInfo(0, 8000, 0, 0)\n");
        sb.Append("Debug.SetPlayerInfo(1, 8000, 0, 0)\n");
        sb.Append("EraCardTable={");
        foreach (int id in AllPortedIds) sb.Append('[').Append(id).Append("]=true,");
        sb.Append("}\n");
        foreach (int id in AllPortedIds)
        {
            string loc = (id >= 59000 && id < 60000) ? "LOCATION_EXTRA" : "LOCATION_DECK";
            sb.Append($"Debug.AddCard({id},0,0,{loc},0,POS_FACEDOWN)\n");
        }
        sb.Append("Debug.ReloadFieldEnd()\n");

        var (board, _, _) = RunScenario(sb.ToString(), (p, i) => null, maxSteps: 10);
        Assert.AreEqual(77, AllPortedIds.Length, "Expected 77 newly ported EraGeneric cards");
        int totalLoaded = board.Players[0].Deck.Count + board.Players[0].Extra.Count;
        Assert.AreEqual(77, totalLoaded, "All 77 EraGeneric cards must load cleanly into Deck/Extra");
    }

    [Test]
    public static void MailfactorRequiresAnotherGenderlessDarkMachineInDeck()
    {
        // Self, LIGHT Machine, gendered DARK Machine and DARK Spellcaster are all ineligible.
        const string lua = @"
EraGenderTable={[77841719]=1}
Debug.ReloadFieldBegin(0,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39669,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(79875176,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
for _,code in ipairs({39669,83629030,77841719,46986414}) do
    Debug.AddCard(code,0,0,LOCATION_DECK,0,POS_FACEDOWN)
end
Debug.ReloadFieldEnd()";
        bool checkedHand = false;
        RunScenario(lua, (p, _) =>
        {
            if (p.Kind != OcgPromptKind.IdleCommand) return DefaultSelect(p);
            Assert.AreEqual(-1, FindAct(p, 39669));
            checkedHand = true;
            return null;
        });
        Assert.IsTrue(checkedHand);
    }

    [Test]
    public static void MailfactorDoesNotEquipAfterFailedTakeover()
    {
        const string lua = @"
Debug.ReloadFieldBegin(DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39669,0,0,LOCATION_GRAVE,0,POS_FACEUP)
local tc=Debug.AddCard(79875176,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
local immune=Effect.CreateEffect(tc)
immune:SetType(EFFECT_TYPE_SINGLE)
immune:SetCode(EFFECT_IMMUNE_EFFECT)
immune:SetValue(function(e,te) return te:IsActiveType(TYPE_MONSTER) end)
tc:RegisterEffect(immune)
Debug.ReloadFieldEnd()";
        bool activated = false, resolved = false;
        var (board, hits, _) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind != OcgPromptKind.IdleCommand) return DefaultSelect(p);
            if (activated) { resolved = true; return null; }
            int index = FindAct(p, 39669);
            Assert.GreaterOrEqual(index, 0);
            activated = true;
            return p.Activate(index);
        });
        Assert.IsTrue(resolved);
        Assert.IsTrue(board.Players[0].Grave.Any(c => c.Code == 39669));
        Assert.IsTrue(board.Players[1].MZone.Any(c => c?.Code == 79875176));
        Assert.IsFalse(hits.Any(h => h.Id == "duel:39669:hijack"));
    }

    [Test]
    public static void MailfactorSearchEquipReactionsAndRemoval()
    {
        Init();
        const int mail = 39669, wearer = 79875176, search = 39600, typhoon = 5318639;
        uint[][] decks = {
            new uint[] { wearer, 46986414, 46986414, 46986414 },
            new uint[] { mail, mail, mail, typhoon, search, search, 83629030, 77841719, 46986414 }
        };
        using var host = new OcgDuelHost(39669, decks, new[] { Array.Empty<uint>(), Array.Empty<uint>() },
            0, false, false, startHands: new[] { 1, 3 }, topCards: decks,
            genders: new Dictionary<int, int> { [wearer] = 1, [77841719] = 1 });
        int hijacks = 0;
        host.StageNotified += (id, seat, values) =>
        {
            if (!id.StartsWith("duel:39669:", StringComparison.Ordinal)) return;
            Assert.AreEqual("duel:39669:hijack", id);
            Assert.AreEqual(1, seat);
            CollectionAssert.AreEqual(new[] { mail, 0, 1, 0, wearer }, values);
            EraEventChecks.AssertDuelNotifyMatchesComPolarity(id, values[0], values[4]);
            hijacks++;
        };
        var p = host.Prompt;
        var us = host.Board.Players[1];
        var opponent = host.Board.Players[0];
        void Idle(int seat)
        {
            for (int i = 0; i < 30 && host.AwaitingHuman && p.Kind != OcgPromptKind.IdleCommand; i++)
            {
                if (p.Kind == OcgPromptKind.SelectCard && p.Cards.Any(c => c.Card.Location == OcgLocation.Deck))
                    Assert.IsTrue(p.Cards.All(c => c.Card.Code == search), "Only genderless DARK Machines can be added");
                int sacrifice = p.Kind == OcgPromptKind.SelectCard
                    ? p.Cards.FindIndex(c => c.Card.Location == OcgLocation.MZone && c.Card.Code == mail) : -1;
                // Resolve compulsory effects and save Typhoon for the removal check.
                int forced = p.Kind == OcgPromptKind.SelectChain ? p.Activatable.FindIndex(a => a.Forced) : -1;
                host.Reply(forced >= 0 ? p.Chain(forced)
                    : p.Kind is OcgPromptKind.YesNo or OcgPromptKind.EffectYesNo ? p.No()
                    : sacrifice >= 0 ? p.Select(new[] { sacrifice }) : DefaultSelect(p));
            }
            Assert.IsEmpty(scriptErrors);
            Assert.IsNull(host.Error);
            Assert.IsTrue(host.AwaitingHuman);
            Assert.AreEqual(OcgPromptKind.IdleCommand, p.Kind,
                string.Join(", ", p.Activatable.Select(a => $"{a.Card.Code} forced={a.Forced}")));
            Assert.AreEqual(seat, host.PromptSeat);
        }
        void Activate(int code, byte location)
        {
            int index = p.Activatable.FindIndex(a => a.Card.Code == code && a.Card.Location == location);
            Assert.GreaterOrEqual(index, 0, $"Cannot activate {code} from {location}");
            host.Reply(p.Activate(index));
            Idle(1);
        }
        host.Step();
        Idle(0);
        host.Reply(p.Summon(0));
        Idle(0);
        host.Reply(p.EndPhase());
        Idle(1);
        Assert.AreNotEqual(0u, us.Hand.First(c => c.Code == mail).Type & OcgEraCards.TypeUnion);
        host.Reply(p.Summon(0));
        Idle(1);
        Activate(mail, OcgLocation.Hand);
        Assert.AreEqual(2, us.Grave.Count(c => c.Code == mail));
        Assert.AreEqual(1, us.Hand.Count(c => c.Code == search));
        Assert.IsFalse(p.Activatable.Any(a => a.Card.Code == mail && a.Card.Location == OcgLocation.Hand));
        Activate(mail, OcgLocation.Grave);
        Assert.AreEqual(1900, us.MZone.Single(c => c?.Code == wearer).Attack);
        Assert.IsTrue(us.SZone.Any(c => c?.Code == mail));
        Assert.AreEqual(1, hijacks);
        host.Reply(p.EndPhase());
        Idle(0);
        Assert.AreEqual(2, hijacks);
        host.Reply(p.EndPhase());
        Idle(1);
        Assert.AreEqual(3, hijacks);
        Activate(typhoon, OcgLocation.Hand);
        Assert.AreEqual(2, us.Grave.Count(c => c.Code == mail));
        Assert.IsTrue(opponent.Grave.Any(c => c.Code == wearer));
        host.Reply(p.EndPhase());
        Idle(0);
        Assert.AreEqual(3, hijacks, "No reactions after the equip leaves");
    }

    [Test]
    public static void LustCarvingSuccubusAndTortureMachine()
    {
        // 39490 discards self to search 79490; 39600 gains +500 ATK per S&T you control (1750 + 2*500 = 2750)
        string lua = GenderHeader + @"
EraCardTable={[39490]=true,[79490]=true,[39600]=true,[79608]=true}
Debug.ReloadFieldBegin(DUEL_SIMPLE_AI, 5)
Debug.SetPlayerInfo(0, 8000, 0, 0)
Debug.SetPlayerInfo(1, 8000, 0, 0)
Debug.AddCard(39490,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(79490,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39600,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(79608,0,0,LOCATION_SZONE,0,POS_FACEUP)
Debug.AddCard(79608,0,0,LOCATION_SZONE,1,POS_FACEUP)
Debug.ReloadFieldEnd()
";
        bool activated = false;
        var (board, _, _) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!activated)
                {
                    int idx = FindAct(p, 39490);
                    if (idx >= 0) { activated = true; return p.Activate(idx); }
                }
                return null;
            }
            return DefaultSelect(p);
        });

        Assert.IsTrue(activated, "39490 hand effect must activate");
        Assert.IsTrue(board.Players[0].Hand.Any(c => c.Code == 79490), "39490 must search 79490");
        var tm = board.Players[0].MZone.FirstOrDefault(c => c != null && c.Code == 39600);
        Assert.IsNotNull(tm, "39600 must be on field");
        Assert.AreEqual(2750, tm.Attack, "39600 must have 1750 + 2*500 = 2750 ATK");
    }

    [Test]
    public static void ParasidoteWaspGeneratesPersistentEffectToken139614()
    {
        // 39614 Normal Summoned -> shuffles 139614 into opponent's Deck (persists in Deck, not vanished!)
        string lua = GenderHeader + @"
EraCardTable={[39614]=true,[139614]=true}
Debug.ReloadFieldBegin(DUEL_SIMPLE_AI, 5)
Debug.SetPlayerInfo(0, 8000, 0, 0)
Debug.SetPlayerInfo(1, 8000, 0, 0)
Debug.AddCard(39614,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(60303688,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(68468459,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(60303688,1,1,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        bool summoned = false;
        var (board, hits, _) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!summoned && p.Summonable.Count > 0)
                {
                    summoned = true;
                    return p.Summon(0);
                }
                return null;
            }
            return DefaultSelect(p, 39614);
        });

        Assert.IsTrue(summoned, "39614 must be Tribute Summoned");
        Assert.IsTrue(board.Players[1].Deck.Any(c => c.Code == 139614), "139614 must persist in opponent's Deck");
        Assert.IsTrue(hits.Any(h => h.Id == "duel:39614:parasite"), "39614 must emit duel:39614:parasite");
    }

    [Test]
    public static void Spells_WhipAndSexualArena()
    {
        // 79491 deals 500 damage; 79619 pays half LP and sets genderless monster to 0/0
        string lua = GenderHeader + @"
EraCardTable={[79491]=true,[79619]=true}
Debug.ReloadFieldBegin(DUEL_SIMPLE_AI, 5)
Debug.SetPlayerInfo(0, 8000, 0, 0)
Debug.SetPlayerInfo(1, 8000, 0, 0)
Debug.AddCard(79491,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(79619,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(39600,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(60303688,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        int stepAct = 0;
        var (board, hits, _) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (stepAct == 0)
                {
                    int idx = FindAct(p, 79491);
                    if (idx >= 0) { stepAct = 1; return p.Activate(idx); }
                }
                if (stepAct == 1)
                {
                    int idx = FindAct(p, 79619);
                    if (idx >= 0) { stepAct = 2; return p.Activate(idx); }
                }
                return null;
            }
            return DefaultSelect(p);
        });

        Assert.AreEqual(4000, board.Players[0].LP, "79619 must pay half LP (8000 -> 4000)");
        Assert.AreEqual(7500, board.Players[1].LP, "79491 must deal 500 damage (8000 -> 7500)");
        var gl = board.Players[1].MZone.FirstOrDefault(c => c != null && c.Code == 39600);
        Assert.IsNotNull(gl, "Genderless monster 39600 must be on opponent's field");
        Assert.AreEqual(0, gl.Attack, "79619 must set genderless monster ATK to 0");
        Assert.AreEqual(0, gl.Defense, "79619 must set genderless monster DEF to 0");
        Assert.IsTrue(hits.Any(h => h.Id == "duel:79491:whip"), "79491 must emit whip trigger");
    }

    [Test]
    public static void TimeStopSwitchAndReleaseButtonLifecycle()
    {
        // Pre-set 99602 -> freezes opp female & adds 199602 to hand -> activate 199602 -> releases freeze & vanishes from duel
        string lua = GenderHeader + @"
EraCardTable={[99602]=true,[199602]=true}
Debug.ReloadFieldBegin(DUEL_SIMPLE_AI, 5)
Debug.SetPlayerInfo(0, 8000, 0, 0)
Debug.SetPlayerInfo(1, 8000, 0, 0)
Debug.AddCard(99602,0,0,LOCATION_SZONE,0,POS_FACEDOWN)
Debug.AddCard(79491,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(60303688,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(60303688,1,1,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        int phase = 0;
        var (board, hits, _) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (phase == 0)
                {
                    int idx = FindAct(p, 99602);
                    if (idx >= 0) { phase = 1; return p.Activate(idx); }
                }
                if (phase == 1)
                {
                    int idx = FindAct(p, 199602);
                    if (idx >= 0) { phase = 2; return p.Activate(idx); }
                }
                return null;
            }
            return DefaultSelect(p);
        });

        Assert.AreEqual(2, phase, "Both 99602 and generated 199602 must activate");
        Assert.IsFalse(board.Players[0].Grave.Any(c => c.Code == 199602), "199602 must vanish from duel (not go to GY)");
        Assert.IsTrue(hits.Any(h => h.Id == "duel:99602:timestop"), "99602 must emit timestop");
        Assert.IsTrue(hits.Any(h => h.Id == "duel:199602:release"), "199602 must emit release");
        var frozen = hits.Single(h => h.Id == "duel:99602:timestop").Cards;
        var target = frozen.Single(c => c.Role == 1);
        Assert.AreEqual(0x101, target.State, "Only the selected female should be time-stopped");
        var field = frozen.Where(c => c.Role == -2 && c.Code == 60303688).ToArray();
        Assert.AreEqual(2, field.Length);
        Assert.AreEqual(target.State, field.Single(c => c.Copy == target.Copy).State);
        Assert.AreEqual(1, field.Single(c => c.Copy != target.Copy).State);
        var released = hits.Single(h => h.Id == "duel:199602:release").Cards.Single(c => c.Role == 1);
        Assert.AreEqual(target.Copy, released.Copy);
        Assert.AreEqual(1, released.State, "The release event itself sees the cleared flag");
    }

    [Test]
    public static void GoblinAlphaSuppliesOnlyItsEquippedMonsterUntilRemoval()
    {
        string lua = GenderHeader + @"
EraGenderTable[39650]=2
EraGenderTable[59650]=2
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39650,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(59650,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(14558127,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(14558127,1,1,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
local e=Effect.GlobalEffect()
e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
e:SetCode(EVENT_CHAIN_END)
e:SetOperation(function()
    for i=0,4 do
        local captive=Duel.GetFieldCard(0,LOCATION_SZONE,i)
        local alpha=captive and captive:GetEquipTarget()
        if alpha and alpha:IsCode(59650) then
            Duel.SendtoGrave(captive,REASON_RULE)
            Era.NotifyCards(0,alpha,{captive})
            Stage.Notify('released_captive',0)
            return
        end
    end
end)
Duel.RegisterEffect(e,0)
";
        bool summoned = false;
        var (board, hits, _) = RunScenario(lua, (p, _) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand) return p.BattlePhase();
            if (p.Kind != OcgPromptKind.BattleCommand) return DefaultSelect(p);
            if (summoned) return null;
            int index = FindAct(p, 59650);
            Assert.GreaterOrEqual(index, 0, "Goblin Alpha's Battle Phase summon must be available");
            summoned = true;
            return p.Activate(index);
        });
        // The summon notice captures the attachment before chain-end removal. The equip reaction waits for the End Phase.
        var equipped = hits.Single(h => h.Id == "duel:59650:summon").Cards;
        var captive = equipped.Single(c => c.Role == 1);
        var free = equipped.Single(c => c.Role == -2 && c.Code == 14558127);
        Assert.AreEqual(14558127, captive.Code);
        Assert.AreNotEqual(captive.Copy, free.Copy);
        var link = equipped.Single(c => c.Role == -4);
        Assert.AreEqual(59650, link.Origin, "The host supplies the captive's tags");
        Assert.AreEqual(captive.Copy, link.Copy);
        Assert.AreEqual(captive.Code, link.Code);
        Assert.IsTrue(board.Players[1].Grave.Any(c => c.Code == 14558127));
        var released = hits.Single(h => h.Id == "released_captive").Cards;
        Assert.AreEqual(captive.Copy, released.Single(c => c.Role == 1).Copy);
        Assert.IsFalse(released.Any(c => c.Role == -3 || c.Role == -4));
    }

    [Test]
    public static void TwoEquipProvidersFollowOneMonsterAndClearIndependently()
    {
        string lua = GenderHeader + @"
Debug.ReloadFieldBegin(DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local host=Debug.AddCard(60303688,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(60303688,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
local first=Debug.AddCard(79600,0,0,LOCATION_SZONE,0,POS_FACEUP)
local second=Debug.AddCard(79650,0,0,LOCATION_SZONE,1,POS_FACEUP)
assert(Debug.PreEquip(first,host))
assert(Debug.PreEquip(second,host))
Debug.ReloadFieldEnd()
local e=Effect.GlobalEffect()
e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
e:SetCode(EVENT_PHASE_START+PHASE_STANDBY)
e:SetOperation(function()
    Era.NotifyCards(0,first,{host})
    Stage.Notify('both_providers',0)
    Duel.SendtoGrave(first,REASON_RULE)
    Era.NotifyCards(0,second,{host})
    Stage.Notify('second_provider',0)
    Duel.SendtoGrave(second,REASON_RULE)
    Era.NotifyCards(0,nil,{host})
    Stage.Notify('no_providers',0)
end)
Duel.RegisterEffect(e,0)
";
        var (_, hits, _) = RunScenario(lua, (p, i) => null);
        var both = hits.Single(h => h.Id == "both_providers").Cards;
        int host = both.Single(c => c.Role == 1).Copy;
        foreach (var hit in hits.Where(h => h.Id == "both_providers" || h.Id == "second_provider" || h.Id == "no_providers"))
        {
            Assert.AreEqual(host, hit.Cards.Single(c => c.Role == 1).Copy);
            Assert.IsFalse(hit.Cards.Any(c => c.Role == -4), "The equipped cards are spells, not captive monsters");
            var providers = hit.Cards.Where(c => c.Role == -3).ToArray();
            Assert.IsTrue(providers.All(c => c.Copy == host && c.Code == 60303688), "The other identical monster stays clear");
            var expected = hit.Id == "both_providers" ? new[] { 79600, 79650 }
                : hit.Id == "second_provider" ? new[] { 79650 } : Array.Empty<int>();
            CollectionAssert.AreEquivalent(expected, providers.Select(c => c.Origin).Distinct().ToArray(), hit.Id);
        }
    }

    [Test]
    public static void ContinuousPresentationFollowsRecipientsAndSources()
    {
        string lua = GenderHeader + @"
Debug.ReloadFieldBegin(DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(79630,0,0,LOCATION_SZONE,0,POS_FACEUP)
Debug.AddCard(79631,0,0,LOCATION_SZONE,1,POS_FACEUP)
Debug.AddCard(60303688,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(68468459,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
local later=Debug.AddCard(60303688,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
local e=Effect.GlobalEffect()
e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
e:SetCode(EVENT_PHASE_START+PHASE_STANDBY)
e:SetOperation(function()
    local a=Duel.GetFieldCard(0,LOCATION_MZONE,0)
    local b=Duel.GetFieldCard(0,LOCATION_MZONE,1)
    Era.NotifyCards(0,a,{b})
    Stage.Notify('initial',0)
    Duel.SpecialSummon(later,0,0,0,true,true,POS_FACEUP_ATTACK)
    Era.NotifyCards(0,later,{a})
    Stage.Notify('joined',0)
    Duel.SendtoGrave(Duel.GetFieldGroup(0,LOCATION_SZONE,0),REASON_RULE)
    Era.NotifyCards(0,later,{a})
    Stage.Notify('cleared',0)
end)
Duel.RegisterEffect(e,0)
";
        var (_, hits, _) = RunScenario(lua, (p, i) =>
            p.Kind == OcgPromptKind.SelectPlace ? DefaultSelect(p) : (OcgReply?)null);
        const int both = 1024 | 8192;
        int Status(string id, int index) => (hits.Single(h => h.Id == id).Cards[index].State >> 8) & both;
        Assert.AreEqual(both, Status("initial", 0));
        Assert.AreEqual(0, Status("initial", 1));
        Assert.AreEqual(both, Status("joined", 0));
        Assert.AreEqual(0, Status("cleared", 0));
        Assert.AreEqual(0, Status("cleared", 1));
    }

    [Test]
    public static void EventCardCopiesSurviveZoneChangesAndSplitMessages()
    {
        string lua = GenderHeader + @"
Debug.ReloadFieldBegin(DUEL_SIMPLE_AI, 5)
Debug.SetPlayerInfo(0, 8000, 0, 0)
Debug.SetPlayerInfo(1, 8000, 0, 0)
for i=0,4 do Debug.AddCard(60303688,0,0,LOCATION_MZONE,i,POS_FACEUP_ATTACK) end
Debug.ReloadFieldEnd()
local e=Effect.GlobalEffect()
e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
e:SetCode(EVENT_PHASE_START+PHASE_STANDBY)
e:SetOperation(function()
    local a=Duel.GetFieldCard(0,LOCATION_MZONE,0)
    local b=Duel.GetFieldCard(0,LOCATION_MZONE,1)
    Era.SetStatus(a,ERA_FLAG_RESTRAINED)
    Era.SetStatus(a,ERA_FLAG_NAKED)
    Era.SetStatus(a,ERA_FLAG_MIND_CONTROLLED)
    Era.SetGender(a,a,ERA_GENDER_MALE)
    Era.SetAroused(a,b,nil,false,b)
    Era.NotifyCards(0,a,{b})
    Stage.Notify('before',0)
    Duel.SendtoGrave(a,REASON_RULE)
    Era.NotifyCards(0,b,{a})
    Stage.Notify('after',0)
end)
Duel.RegisterEffect(e,0)
";
        var (_, hits, _) = RunScenario(lua, (p, i) => null);
        var before = hits.Single(h => h.Id == "before").Cards;
        var after = hits.Single(h => h.Id == "after").Cards;
        Assert.AreEqual(7, before.Length, "The seventh record needs a continuation");
        Assert.AreEqual(5, before.Where(c => c.Role < 0).Select(c => c.Copy).Distinct().Count());
        Assert.AreEqual(0x1E02, before[0].State, "Arousal, restraint, mind control and nakedness coexist with transformed gender");
        Assert.AreEqual(before[0].State, hits.Single(h => h.Id == "duel:0:arousal_set").Cards.Single(c => c.Role == 1).State);
        Assert.AreEqual(1, before[1].State);
        Assert.AreEqual(before[0].Copy, after[1].Copy, "GY target retains physical identity");
        Assert.AreEqual(before[1].Copy, after[0].Copy);
        Assert.AreEqual(1, after[1].State, "Zone reset clears status and gender overrides");
    }

    [Test]
    public static void DarumaKarmaSwapsGendersAndSendsGenderless()
    {
        // 99606 swaps Male <-> Female and sends genderless 39600 to GY
        string lua = GenderHeader + @"
EraCardTable={[99606]=true,[39600]=true}
Debug.ReloadFieldBegin(DUEL_SIMPLE_AI, 5)
Debug.SetPlayerInfo(0, 8000, 0, 0)
Debug.SetPlayerInfo(1, 8000, 0, 0)
Debug.AddCard(99606,0,0,LOCATION_SZONE,0,POS_FACEDOWN)
Debug.AddCard(60303688,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39600,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(68468459,1,1,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        bool activated = false;
        var (board, hits, _) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!activated)
                {
                    int idx = FindAct(p, 99606);
                    if (idx >= 0) { activated = true; return p.Activate(idx); }
                }
                return null;
            }
            return DefaultSelect(p);
        });

        Assert.IsTrue(activated, "99606 must activate");
        Assert.IsTrue(board.Players[1].Grave.Any(c => c.Code == 39600), "Genderless monster 39600 must be sent to GY");
        Assert.IsTrue(board.Players[0].MZone.Any(c => c != null && c.Code == 60303688), "Swapped female 60303688 must remain on field");
        Assert.IsTrue(board.Players[1].MZone.Any(c => c != null && c.Code == 68468459), "Swapped male 68468459 must remain on field");
        Assert.IsTrue(hits.Any(h => h.Id == "duel:99606:karma"), "99606 must emit karma");
        var cards = hits.Single(h => h.Id == "duel:99606:karma").Cards;
        Assert.AreEqual(2, cards.Single(c => c.Role > 0 && c.Origin == 60303688).State);
        Assert.AreEqual(1, cards.Single(c => c.Role > 0 && c.Origin == 68468459).State);
    }

    [Test]
    public static void PornoToonWorldGeneratesBookmarkAndTakesControl()
    {
        // 79671 activates, pays 1000 LP to generate 179671 (option index 1), then activates 179671 to take control of opp female
        string lua = GenderHeader + @"
EraCardTable={[79671]=true,[179671]=true}
Debug.ReloadFieldBegin(DUEL_SIMPLE_AI, 5)
Debug.SetPlayerInfo(0, 8000, 0, 0)
Debug.SetPlayerInfo(1, 8000, 0, 0)
Debug.AddCard(79671,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(60303688,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        int step = 0;
        var (board, hits, _) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (step == 0)
                {
                    int idx = FindAct(p, 79671);
                    if (idx >= 0) { step = 1; return p.Activate(idx); }
                }
                if (step == 1)
                {
                    int idx = FindAct(p, 79671);
                    if (idx >= 0) { step = 2; return p.Activate(idx); }
                }
                if (step == 2)
                {
                    int idx = FindAct(p, 179671);
                    if (idx >= 0) { step = 3; return p.Activate(idx); }
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.Option)
                return p.Choose(1); // 179671 Newlywed Bookmark
            return DefaultSelect(p);
        });

        Assert.AreEqual(3, step, "79671 activate -> generate 179671 -> equip 179671 must all succeed");
        Assert.AreEqual(7000, board.Players[0].LP, "79671 must cost 1000 LP");
        Assert.IsTrue(board.Players[0].MZone.Any(c => c != null && c.Code == 60303688), "179671 must take control of opponent's female monster");
        Assert.IsTrue(hits.Any(h => h.Id == "duel:79671:generate"), "79671 must emit generate");
    }
}
