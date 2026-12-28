using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels;
using MistEra.Duels.Ocg;
using NUnit.Framework;

// Per-card automated tests for:
// - Official OCG Power Patron (0x1CE), Artmage (0x1CD), DoomZ (0x1D2), Elfnote (0x1D8), Theorealize (0x1E0), Ars Magna (0x1E6)
// - ERAOCG 45.SexPatron (42501-42508, 666 Token, 78901-78903, 97001-97003)
// - StageNotify AP polarity checks + preset deck playouts
public static class OcgPowerPatronChecks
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

    static readonly List<string> scriptErrors = new List<string>();
    static int serial;

    static void Init()
    {
        string projectRoot = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        string data = Path.Combine(projectRoot, "Data");
        OcgLibrary.InitializeDefault(data);
        string ocgCards = Directory.Exists(Path.Combine(projectRoot, "Mods", "OcgScripts", "Cards", "OCG"))
            ? Path.Combine(projectRoot, "Mods", "OcgScripts", "Cards", "OCG")
            : Path.Combine(data, "Cards", "OCG");
        string eraCards = Directory.Exists(Path.Combine(projectRoot, "Mods", "OcgScriptsEra", "Cards", "ERAOCG_nsfw"))
            ? Path.Combine(projectRoot, "Mods", "OcgScriptsEra", "Cards", "ERAOCG_nsfw")
            : Path.Combine(data, "Cards", "ERAOCG_nsfw");
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(ocgCards, "PowerPatron.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(ocgCards, "Artmage.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(ocgCards, "DoomZ.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(ocgCards, "Elfnote.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(eraCards, "EraSexPatron.json")));
        OcgLibrary.ScriptError -= OnScriptError;
        OcgLibrary.ScriptError += OnScriptError;
        scriptErrors.Clear();
    }

    static void OnScriptError(IntPtr duel, string text) { lock (scriptErrors) scriptErrors.Add(text); }

    static string WrapScenario(string bodyLua, string postReloadLua = null)
    {
        var sb = new System.Text.StringBuilder("EraGenderTable={");
        int[] females = {
            34541940, 97434754, 74631897, 53589300,
            54265980,
            13597785, 59581480, 85976588, 56651978,
            31822037,
            42501, 42502, 42503, 42505, 42506, 42507, 42508
        };
        int[] males = { 97556336, 60946049, 27184601, 70488851, 666, 42504 };
        foreach (int id in females) sb.Append('[').Append(id).Append("]=1,");
        foreach (int id in males) sb.Append('[').Append(id).Append("]=2,");
        sb.Append("}\nEraCharacterTable={");
        foreach (int id in OcgLibrary.AllCharacterCardIds()) sb.Append('[').Append(id).Append("]=true,");
        sb.Append("}\nDebug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)\n");
        sb.Append("Debug.SetPlayerInfo(0,8000,0,0)\n");
        sb.Append("Debug.SetPlayerInfo(1,8000,0,0)\n");
        sb.Append(bodyLua);
        sb.Append("\nDebug.ReloadFieldEnd()\n");
        if (!string.IsNullOrEmpty(postReloadLua)) sb.Append(postReloadLua).Append('\n');
        return sb.ToString();
    }

    static (OcgBoard board, List<TriggerHit> hits) RunScenario(
        string bodyLua,
        Func<OcgPrompt, int, OcgReply?> decide,
        int maxSteps = 200,
        uint seed = 0,
        string postReloadLua = null)
    {
        Init();
        string name = "ocgpowerpatronchecks_" + System.Threading.Interlocked.Increment(ref serial) + ".lua";
        OcgLibrary.SetVirtualScript(name, WrapScenario(bodyLua, postReloadLua));
        var hits = new List<TriggerHit>();
        var board = new OcgBoard();
        using (var duel = OcgDuel.Create(seed == 0 ? 7000 + (uint)serial : seed))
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
                            FirstTarget = vals.Count > 4 ? vals[4] : 0,
                        });
                    }
                    else if (OcgPrompt.IsPrompt(b[o]))
                    {
                        prompt.Parse(b, o);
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
        Assert.IsEmpty(scriptErrors, "Lua script errors:\n" + string.Join("\n", scriptErrors));
        foreach (var h in hits)
        {
            if (h.Id.StartsWith("duel:0:")) continue;
            EraEventChecks.AssertDuelNotifyMatchesComPolarity(h.Id, h.Doer, h.FirstTarget);
        }
        return (board, hits);
    }

    static int FindAct(OcgPrompt p, uint code)
    {
        for (int i = 0; i < p.Activatable.Count; i++)
            if (p.Activatable[i].Card.Code == code) return i;
        return -1;
    }

    static int FindSum(OcgPrompt p, uint code)
    {
        for (int i = 0; i < p.Summonable.Count; i++)
            if (p.Summonable[i].Code == code) return i;
        return -1;
    }

    static int FindSp(OcgPrompt p, uint code)
    {
        for (int i = 0; i < p.SpSummonable.Count; i++)
            if (p.SpSummonable[i].Code == code) return i;
        return -1;
    }

    static OcgCardInfo FindMZone(OcgPlayerBoard pb, uint code)
    {
        foreach (var c in pb.MZone) if (c != null && c.Code == code) return c;
        return null;
    }

    static OcgCardInfo FindSZone(OcgPlayerBoard pb, uint code)
    {
        foreach (var c in pb.SZone) if (c != null && c.Code == code) return c;
        return null;
    }

    static OcgReply DefaultSelect(OcgPrompt p)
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
        if (p.Kind == OcgPromptKind.SelectUnselect)
        {
            if (p.Finishable) return p.Finish();
            return p.Cards.Count > 0 ? p.Pick(0) : p.Finish();
        }
        if (p.Kind == OcgPromptKind.SelectSum)
        {
            var idx = new List<int>();
            for (int i = 0; i < p.Cards.Count; i++) idx.Add(i);
            return p.Select(idx);
        }
        if (p.Kind == OcgPromptKind.SelectCard || p.Kind == OcgPromptKind.SelectTribute)
        {
            var idx = new List<int>();
            for (int i = 0; i < Math.Max(1, p.Min); i++) idx.Add(i);
            return p.Select(idx);
        }
        if (p.Kind == OcgPromptKind.EffectYesNo || p.Kind == OcgPromptKind.YesNo) return p.Yes();
        if (p.Kind == OcgPromptKind.Option || p.Kind == OcgPromptKind.AnnounceNumber) return p.Choose(0);
        if (p.Kind == OcgPromptKind.SelectChain) return p.Activatable.Count > 0 ? p.Chain(0) : p.Pass();
        return p.Pass();
    }

    [Test]
    public static void Card78901_EncounterSpawnsTokenSetsSTAndGYRevivesFemale()
    {
        int idle = 0;
        var (board, hits) = RunScenario(@"
Debug.AddCard(78901,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(34541940,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(97001,0,0,LOCATION_DECK,0,POS_FACEDOWN)
", (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                idle++;
                if (idle == 1)
                {
                    int act = FindAct(p, 78901);
                    if (act >= 0) return p.Activate(act);
                }
                if (idle == 2)
                {
                    int act = FindAct(p, 78901);
                    if (act >= 0) return p.Activate(act);
                }
                return null;
            }
            return DefaultSelect(p);
        });

        Assert.IsNotNull(FindMZone(board.Players[0], 666), "78901 spawns Token 666");
        Assert.IsNotNull(FindSZone(board.Players[0], 97001), "78901 Sets Sex-Patron Trap from Deck");
        Assert.IsNotNull(FindMZone(board.Players[0], 34541940), "78901 GY effect SS female from hand");
        Assert.IsTrue(board.Players[0].Removed.Any(c => c.Code == 78901), "78901 banished from GY");
        Assert.IsFalse(hits.Any(h => h.Id == "duel:78901:encounter"), "78901 has no EROTIC_MOVE in JP ERB (trimmed)");
    }

    [Test]
    public static void Card42508And78903_MaidenSearchesSagittaAndSummonsWorldFemale()
    {
        int idle = 0;
        var (board, _) = RunScenario(@"
Debug.AddCard(42508,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(78903,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(78901,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(34541940,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(54265980,0,0,LOCATION_DECK,0,POS_FACEDOWN)
", (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                idle++;
                if (idle == 1)
                {
                    int sum = FindSum(p, 42508);
                    if (sum >= 0) return p.Summon(sum);
                }
                if (idle == 2)
                {
                    int act = FindAct(p, 78903);
                    if (act >= 0) return p.Activate(act);
                }
                if (idle == 3)
                {
                    int act = FindAct(p, 42508);
                    if (act >= 0) return p.Activate(act);
                }
                return null;
            }
            return DefaultSelect(p);
        });

        Assert.IsNotNull(FindSZone(board.Players[0], 78903), "78903 activated in Field Zone");
        Assert.IsTrue(board.Players[0].Hand.Any(c => c.Code == 78901), "78903 searched Sex-Patron Spell");
        Assert.IsTrue(board.Players[0].Grave.Any(c => c.Code == 42508), "42508 tributed self");
        Assert.IsTrue(FindMZone(board.Players[0], 34541940) != null || FindMZone(board.Players[0], 54265980) != null,
            "42508 SS female Artmage/DoomZ/Elfnote from Deck");
    }

    [Test]
    public static void Card42501_42502_42503_AltExtraDeckSummonEffectsAndPolarity()
    {
        int idle = 0;
        var (board, hits) = RunScenario(@"
Debug.AddCard(666,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(34541940,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(97434754,0,0,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
Debug.AddCard(54265980,0,0,LOCATION_MZONE,3,POS_FACEUP_ATTACK)
Debug.AddCard(78901,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(42501,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(42502,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(42503,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(97001,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(97002,0,0,LOCATION_DECK,0,POS_FACEDOWN)
", (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                idle++;
                if (idle == 1)
                {
                    int ss = FindSp(p, 42501);
                    if (ss >= 0) return p.SpSummon(ss);
                }
                if (idle == 2)
                {
                    int ss = FindSp(p, 42502);
                    if (ss >= 0) return p.SpSummon(ss);
                }
                if (idle == 3)
                {
                    int ss = FindSp(p, 42503);
                    if (ss >= 0) return p.SpSummon(ss);
                }
                if (idle == 4)
                {
                    int act = FindAct(p, 42502);
                    if (act >= 0) return p.Activate(act);
                }
                if (idle == 5)
                {
                    int act = FindAct(p, 42503);
                    if (act >= 0) return p.Activate(act);
                }
                if (idle == 6)
                {
                    int act = FindAct(p, 42503);
                    if (act >= 0) return p.Activate(act);
                }
                return null;
            }
            return DefaultSelect(p);
        });

        Assert.IsNotNull(FindMZone(board.Players[0], 42501), "42501 alt SS");
        Assert.IsNotNull(FindMZone(board.Players[0], 42502), "42502 alt SS");
        Assert.IsNotNull(FindSZone(board.Players[0], 42503), "42503 equipped to Duelist 666");
        Assert.IsTrue(board.Players[0].Removed.Any(c => c.Code == 54265980), "42503 banished DoomZ from GY");
        Assert.IsTrue(board.Players[0].Hand.Any(c => c.Code == 97001) && board.Players[0].Hand.Any(c => c.Code == 97002),
            "42502 and 42503 searched Sex-Patron cards");

        foreach (var id in new[] { "duel:42501:light", "duel:42502:light", "duel:42503:light", "duel:42502:serve", "duel:42503:serve" })
            Assert.IsTrue(hits.Any(h => h.Id == id), "missing trigger " + id);
    }

    [Test]
    public static void Card42505_42506_42507_SynchroAltSummonsEffectsAndPolarity()
    {
        int idle = 0;
        string diag = "";
        var (board, hits) = RunScenario(@"
Debug.AddCard(666,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(13597785,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(59581480,0,0,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
Debug.AddCard(85976588,0,0,LOCATION_MZONE,3,POS_FACEUP_ATTACK)
Debug.AddCard(78901,0,0,LOCATION_HAND,0,POS_FACEDOWN)
Debug.AddCard(78902,0,0,LOCATION_REMOVED,0,POS_FACEUP)
Debug.AddCard(42505,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(42506,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(42507,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(42508,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(56651978,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(12375297,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(78903,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(97001,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(97001,1,1,LOCATION_HAND,0,POS_FACEDOWN)
", (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                idle++;
                diag += $"[idle{idle}:sp={string.Join(",", p.SpSummonable.Select(x => x.Code))}:act={string.Join(",", p.Activatable.Select(x => x.Card.Code))}] ";
                if (idle == 1)
                {
                    int ss = FindSp(p, 42505);
                    if (ss >= 0) return p.SpSummon(ss);
                }
                if (idle == 2)
                {
                    int ss = FindSp(p, 42506);
                    if (ss >= 0) return p.SpSummon(ss);
                }
                if (idle == 3)
                {
                    int ss = FindSp(p, 42507);
                    if (ss >= 0) return p.SpSummon(ss);
                }
                if (idle == 4)
                {
                    int act = FindAct(p, 42506);
                    if (act >= 0) return p.Activate(act);
                }
                if (idle == 5)
                {
                    int act = FindAct(p, 42507);
                    if (act >= 0) return p.Activate(act);
                }
                return null;
            }
            if (p.Kind == OcgPromptKind.SelectCard && idle == 4)
            {
                for (int k = 0; k < p.Cards.Count; k++)
                    if (p.Cards[k].Card.Code == 59581480) return p.Select(new[] { k });
            }
            return DefaultSelect(p);
        });

        Assert.IsNotNull(FindMZone(board.Players[0], 42505), "42505 alt SS " + diag);
        Assert.IsNotNull(FindMZone(board.Players[0], 59581480), "42506 ① revived 59581480 " + diag);
        Assert.IsTrue(board.Players[0].Grave.Any(c => c.Code == 42506), "42506 tributed self " + diag);
        Assert.IsTrue(board.Players[0].Hand.Any(c => c.Code == 56651978 || c.Code == 42508), "42506 ② added female Elfnote to hand " + diag);
        Assert.IsTrue(board.Players[0].Grave.Any(c => c.Code == 42507), "42507 tributed self " + diag);
        Assert.AreEqual(0, board.Players[1].Hand.Count, "42507 ② shuffled opp random hand card to Deck");
        foreach (var id in new[] { "duel:42505:light", "duel:42506:light", "duel:42507:light", "duel:42506:serve", "duel:42507:serve" })
            Assert.IsTrue(hits.Any(h => h.Id == id), "missing trigger " + id);
    }

    [TestCase(78901u)]
    [TestCase(666u)]
    public static void Card78902And42504_GYFusionSummonHeroAndDominate(uint cost)
    {
        int idle = 0;
        var (board, hits) = RunScenario(@"
Debug.AddCard(666,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(42501,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(42502,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(42503,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(78901,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(78902,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(42504,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(34541940,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(97001,1,1,LOCATION_SZONE,0,POS_FACEDOWN)
", (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                idle++;
                if (idle == 1)
                {
                    int act = FindAct(p, 78902);
                    if (act >= 0) return p.Activate(act);
                }
                if (idle == 2)
                {
                    int act = FindAct(p, 42504);
                    if (act >= 0) return p.Activate(act);
                }
                return null;
            }
            // The field material now reaches the GY and is another legal cost.
            if (idle == 2 && p.Kind == OcgPromptKind.SelectCard && p.Cards.Any(x => x.Card.Code == 78901))
            {
                Assert.IsTrue(p.Cards.Any(x => x.Card.Code == 666));
                return p.Select(new[] { p.Cards.FindIndex(x => x.Card.Code == cost) });
            }
            return DefaultSelect(p);
        });

        Assert.IsNotNull(FindMZone(board.Players[0], 42504), "78902 ② Fusion Summoned 42504 using field+GY");
        Assert.IsTrue(board.Players[0].Removed.Any(c => c.Code == cost), "42504 ② banished selected cost from GY");
        Assert.IsTrue(board.Players[0].Grave.Any(c => c.Code == (cost == 666 ? 78901u : 666u)));
        Assert.IsFalse(hits.Any(h => h.Id == "duel:42504:dominate"), "42504 has no EROTIC_MOVE in JP ERB (trimmed)");
    }

    [Test]
    public static void Card97001_97002_97003_TrapsAndRiteMassBanish()
    {
        int idle = 0;
        string diag = "";
        var (board, hits) = RunScenario(@"
Debug.AddCard(42501,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(42505,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(42503,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(42508,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(97001,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(97002,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(97003,0,0,LOCATION_SZONE,0,POS_FACEDOWN)
Debug.AddCard(78901,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(34541940,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(97434754,1,1,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
", (p, i) =>
        {
            diag += $"[{i}:{p.Kind}:act={string.Join(",", p.Activatable.Select(x => x.Card.Code))}] ";
            if (p.Kind == OcgPromptKind.SelectChain) return p.Pass();
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                idle++;
                if (idle == 1)
                {
                    int act = FindAct(p, 97003);
                    if (act >= 0) return p.Activate(act);
                }
                if (idle == 2)
                {
                    int act = FindAct(p, 97002);
                    if (act >= 0) return p.Activate(act);
                }
                if (idle == 3)
                {
                    int act = FindAct(p, 97001);
                    if (act >= 0) return p.Activate(act);
                }
                return null;
            }
            return DefaultSelect(p);
        });

        Assert.IsTrue(board.Players[1].MZone.All(c => c == null), "97003 banished all opponent cards " + diag);
        Assert.IsTrue(board.Players[1].Removed.Any(c => c.Code == 34541940) && board.Players[1].Removed.Any(c => c.Code == 97434754));
        Assert.IsTrue(board.Players[0].Removed.Any(c => c.Code == 97002), "97002 GY effect resolved " + diag);
        Assert.IsTrue(board.Players[0].Removed.Any(c => c.Code == 97001), "97001 GY recycle + draw resolved " + diag);
        Assert.IsTrue(board.Players[0].Hand.Any(c => c.Code == 78901), "97001 drew 1 " + diag);
        Assert.IsFalse(hits.Any(h => h.Id == "duel:97003:rite"), "97003 has no EROTIC_MOVE in JP ERB (trimmed)");
    }

    [Test]
    public static void SexPatronUnblockedNarration_MatchesSourceLinesAndScriptedEndings()
    {
        string root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        string evPath = Path.Combine(root, "Mods", "OcgScriptsEra", "Events", "Sex", "EraDuel_nsfw", "EraSexPatron_Events.json");
        string locPath = Path.Combine(root, "Mods", "OcgScriptsEra", "Events", "Sex", "EraDuel_nsfw", "EraSexPatron_Events_loc.json");
        var evRoot = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(evPath));
        var locRoot = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(locPath));
        var byId = evRoot["Events"]["list"].ToDictionary(e => (string)e["ID"], e => (Newtonsoft.Json.Linq.JObject)e);
        var zh = (Newtonsoft.Json.Linq.JObject)locRoot["Dictionary"]["Entries"]["zh-cn"];
        var en = (Newtonsoft.Json.Linq.JObject)locRoot["Dictionary"]["Entries"]["en-us"];

        // Expected (eventId, preLines, postLines) for all 11 unblocked routes (42505_serve is blocked on P1).
        var expected = new (string id, int pre, int post)[]
        {
            ("EraDuel_42501_light", 5, 6),
            ("EraDuel_42501_serve", 2, 4),
            ("EraDuel_42502_light", 5, 6),
            ("EraDuel_42502_serve", 2, 3),
            ("EraDuel_42503_light", 5, 7),
            ("EraDuel_42503_serve", 3, 4),
            ("EraDuel_42505_light", 5, 6),
            ("EraDuel_42506_light", 5, 6),
            ("EraDuel_42506_serve", 3, 3),
            ("EraDuel_42507_light", 5, 6),
            ("EraDuel_42507_serve", 2, 3),
        };

        foreach (var (id, pre, post) in expected)
        {
            Assert.IsTrue(byId.ContainsKey(id), "missing event " + id);
            var nodes = byId[id]["events"].ToArray();
            int actionIdx = Array.FindIndex(nodes, n => n["options"] != null);
            Assert.AreEqual(pre, actionIdx, id + " pre-action line count");
            var postNodes = nodes.Skip(actionIdx + 1).ToArray();
            var postLines = postNodes.Where(n => !string.IsNullOrEmpty((string)n["line"])).ToArray();
            Assert.AreEqual(post, postLines.Length, id + " post-action line count");

            // Unconditional post-action narration via silent AP + portraitFromAP + FlushAPReport.
            var opts = nodes[actionIdx]["options"];
            string expectedAfterAction = id == "EraDuel_42503_serve" ? "L250" : "completed";
            Assert.IsTrue((bool?)opts[0]["apSilent"] == true, id + " apSilent");
            Assert.AreEqual(expectedAfterAction, (string)opts[0]["apSuccessLabel"], id + " apSuccessLabel");
            Assert.AreEqual(expectedAfterAction, (string)opts[0]["apFailureLabel"], id + " apFailureLabel");
            Assert.AreEqual(expectedAfterAction, (string)opts[1]["Results"][0]["arguments"][1], id + " continue target");
            if (id == "EraDuel_42503_serve")
            {
                var l250 = postNodes.Single(n => (string)n["label"] == "L250");
                Assert.AreEqual("completed", (string)l250["nextEntryLabel"], id + " L250 -> completed");
            }
            Assert.IsTrue(postNodes.Any(n => (string)n["UISpec"]?["portraitFromAP"] == "resolve"), id + " portraitFromAP");
            Assert.IsTrue(postNodes.Any(n => n["Results"] != null && n["Results"].Any(r => (string)r["Type"] == "FlushAPReport" && (string)r["arguments"][0] == "resolve")), id + " FlushAPReport");

            foreach (var n in nodes)
            {
                string key = (string)n["line"];
                if (string.IsNullOrEmpty(key)) continue;
                string zhVal = (string)zh[key];
                string enVal = (string)en[key];
                Assert.IsFalse(string.IsNullOrWhiteSpace(zhVal), "missing zh-cn: " + key);
                Assert.IsFalse(string.IsNullOrWhiteSpace(enVal), "missing en-us: " + key);
                foreach (char ch in zhVal)
                    Assert.IsFalse((ch >= '\u3040' && ch <= '\u309F') || (ch >= '\u30A0' && ch <= '\u30FF'),
                        "Japanese kana in zh-cn for " + key + ": " + zhVal);
            }
        }

        // Regression: 42503_light includes restored L226 in both locales.
        Assert.IsTrue(zh.ContainsKey("ed_42503_light_L226") && en.ContainsKey("ed_42503_light_L226"),
            "42503_light must include L226");
    }

    [Test]
    public static void CatalogAndLocalization_DuelNameChecksAndEraSexPatronPreset()
    {
        DuelNameChecks.Run();
        var catalog = DuelCatalog.Current;
        var deck = catalog.FromJson(File.ReadAllText(DeckCatalog.FindPreset(DuelCatalog.PresetRoot, "EraSexPatron.json")));
        EraCatalogChecks.CheckPresetSize(
            deck.data.Where(c => c.recipe == null).Sum(c => c.copies),
            deck.data.Where(c => c.recipe != null).Sum(c => c.copies), "EraSexPatron");
        var members = deck.data.Where(c => catalog.Module(c.id) == "EraSexPatron" && c.type != "Token").ToArray();
        Assert.AreEqual(14, members.Length, "EraSexPatron 14 non-token members");
        foreach (var card in members)
        {
            Assert.Greater(card.copies, 0, card.name);
            Assert.IsFalse(string.IsNullOrWhiteSpace(card.desc), card.name);
            CollectionAssert.Contains(card.tags, "E.R.A");
        }
    }

    [Test]
    public static void PresetDecks_PowerPatron_Artmage_DoomZ_EraSexPatron_PlayoutNoScriptErrors()
    {
        Init();
        foreach (string deckName in new[] { "PowerPatron", "Artmage", "DoomZ", "EraSexPatron" })
        {
            string path = DeckCatalog.FindPreset(DuelCatalog.PresetRoot, deckName + ".json");
            Assert.IsTrue(File.Exists(path), "Preset exists: " + deckName);
            string presetJson = File.ReadAllText(path);
            var db = DuelCatalog.Current.FromJson(presetJson);
            var main = db.data.Where(c => c.recipe == null && c.copies > 0).SelectMany(c => Enumerable.Repeat(c.id, c.copies)).ToArray();
            var extra = db.data.Where(c => c.recipe != null && c.copies > 0).SelectMany(c => Enumerable.Repeat(c.id, c.copies)).ToArray();
            if (new DuelDecks.Draft(db, presetJson).Ruleset == DuelDecks.Ruleset.NoRules)
                EraCatalogChecks.CheckPresetSize(main.Length, extra.Length, deckName);
            else
            {
                Assert.AreEqual(40, main.Length, deckName + " main");
                Assert.AreEqual(15, extra.Length, deckName + " extra");
            }

            var sb = new System.Text.StringBuilder();
            for (int p = 0; p < 2; p++)
            {
                foreach (int id in main) sb.Append("Debug.AddCard(").Append(id).Append(',').Append(p).Append(',').Append(p).Append(",LOCATION_DECK,0,POS_FACEDOWN)\n");
                foreach (int id in extra) sb.Append("Debug.AddCard(").Append(id).Append(',').Append(p).Append(',').Append(p).Append(",LOCATION_EXTRA,0,POS_FACEDOWN)\n");
            }
            RunScenario(sb.ToString(), (pr, idx) =>
            {
                if (pr.Kind == OcgPromptKind.IdleCommand)
                {
                    if (pr.Activatable.Count > 0 && idx < 15) return pr.Activate(0);
                    if (pr.Summonable.Count > 0 && idx < 15) return pr.Summon(0);
                    if (pr.SpSummonable.Count > 0 && idx < 15) return pr.SpSummon(0);
                    return pr.EndPhase();
                }
                if (pr.Kind == OcgPromptKind.BattleCommand) return pr.Main2();
                return DefaultSelect(pr);
            }, maxSteps: 60, seed: 7777);
        }
    }

    [Test]
    public static void Card42505_ServeUsesUnifiedPairedFullAssaultPackage()
    {
        string root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        var evJson = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(root,
            "Mods", "OcgScriptsEra", "Events", "Sex", "EraDuel_nsfw", "EraSexPatron_Events.json")));
        var ev = evJson["Events"]["list"].Single(e => (string)e["ID"] == "EraDuel_42505_serve");
        var nodes = ev["events"].ToDictionary(n => (string)n["label"]);
        Assert.IsFalse(nodes.ContainsKey("resolve_1"), "42505_serve must use one unified package instead of two split branches");
        var opt0 = nodes["resolve"]["options"][0];
        var ap = opt0["apPreviews"].Single();
        Assert.AreEqual("com_sex_eraduel_paired_full_assault", (string)ap["com"]);
        Assert.AreEqual("master", (string)ap["doer"]);
        Assert.AreEqual("receiver", (string)ap["receiver"]);
        Assert.AreEqual("master", (string)ap["requiredClimax"]);
        Assert.AreEqual("completed", (string)opt0["apSuccessLabel"]);
        Assert.AreEqual("completed", (string)opt0["apFailureLabel"]);
        Assert.AreEqual("completed", (string)nodes["resolve"]["options"][1]["Results"][0]["arguments"][1]);

        var comJson = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(root,
            "Data", "COM_Defs", "COM_sex", "COM_EraDuel_nsfw.json")));
        var pkg = comJson["COMs"]["list"].Single(c => (string)c["ID"] == "com_sex_eraduel_paired_full_assault");
        Assert.AreEqual("COM_SexPackage, Assembly-CSharp", (string)pkg["$type"]);
        Assert.IsTrue((bool)pkg["requireDoerClimax"]);
        Assert.IsTrue((bool)pkg["clearClimaxDebuffBetweenSteps"]);
        CollectionAssert.AreEqual(
            new[] { "com_sex_P_missionary", "com_sex_P_doggy_A", "com_sex_oral_P_Force" },
            pkg["subCommands"].Select(t => (string)t).ToArray());
    }
}
