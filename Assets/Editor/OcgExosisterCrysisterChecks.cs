using System;
using System.Collections.Generic;
using System.IO;
using MistEra.Duels.Ocg;
using NUnit.Framework;

// Per-card automated tests for Exosister (OCG 0x172), Exosister Lucifar (42104, Original),
// and all 14 EraCrysisters Lua scripts (39780-39783, 59780-59784, 79780-79782, 99780-99781),
// including cross-archetype interoperability, Master Rule adaptations, and StageNotify events.
public class OcgExosisterCrysisterChecks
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
        string data = Path.Combine(Directory.GetParent(UnityEngine.Application.dataPath).FullName, "Data");
        OcgLibrary.InitializeDefault(data);
        string nsfwDir = Path.Combine(data, "Cards", "ERAOCG_nsfw");
        string origDir = Path.Combine(data, "Cards", "ERAOCG_original");
        string ocgDir = Path.Combine(data, "Cards", "OCG");
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(nsfwDir, "EraCrysisters.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(nsfwDir, "EraSlaveTokens.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(origDir, "EraOriginalExosister.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(ocgDir, "Exosister.json")));
        OcgLibrary.ScriptError -= OnScriptError;
        OcgLibrary.ScriptError += OnScriptError;
        scriptErrors.Clear();
    }

    static void OnScriptError(IntPtr duel, string text) { lock (scriptErrors) scriptErrors.Add(text); }

    static (OcgBoard board, List<TriggerHit> hits) RunScenario(string setupLua, Func<OcgPrompt, int, OcgReply?> decide, int maxSteps = 80)
    {
        Init();
        string name = "ocgexocry_" + System.Threading.Interlocked.Increment(ref serial) + ".lua";
        OcgLibrary.SetVirtualScript(name, setupLua);
        var hits = new List<TriggerHit>();
        var board = new OcgBoard();
        using (var duel = OcgDuel.Create(3000 + (uint)serial))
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
                            FirstTarget = vals.Count > 4 ? vals[4] : 0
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
        Assert.IsEmpty(scriptErrors, string.Join("\n", scriptErrors));
        foreach (var h in hits)
            EraEventChecks.AssertDuelNotifyMatchesComPolarity(h.Id, h.Doer, h.FirstTarget);
        return (board, hits);
    }

    static bool HasHit(List<TriggerHit> hits, string id, out TriggerHit found)
    {
        foreach (var h in hits) if (h.Id == id) { found = h; return true; }
        found = default;
        return false;
    }

    static int FindAct(OcgPrompt p, uint code)
    {
        for (int i = 0; i < p.Activatable.Count; i++) if (p.Activatable[i].Card.Code == code) return i;
        return -1;
    }

    static int FindSp(OcgPrompt p, uint code)
    {
        for (int i = 0; i < p.SpSummonable.Count; i++) if (p.SpSummonable[i].Code == code) return i;
        return -1;
    }

    static int FindSum(OcgPrompt p, uint code)
    {
        for (int i = 0; i < p.Summonable.Count; i++) if (p.Summonable[i].Code == code) return i;
        return -1;
    }

    static int CountMZone(OcgPlayerBoard pb, uint code)
    {
        int n = 0;
        foreach (var c in pb.MZone) if (c != null && c.Code == code) n++;
        return n;
    }

    static int CountSZone(OcgPlayerBoard pb, uint code)
    {
        int n = 0;
        foreach (var c in pb.SZone) if (c != null && c.Code == code) n++;
        return n;
    }

    static int CountZone(List<OcgCardInfo> list, uint code)
    {
        int n = 0;
        foreach (var c in list) if (c != null && c.Code == code) n++;
        return n;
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
        if (p.Kind == OcgPromptKind.SelectCard || p.Kind == OcgPromptKind.SelectTribute)
        {
            var idx = new List<int>();
            for (int i = 0; i < Math.Max(1, p.Min); i++) idx.Add(i);
            return p.Select(idx);
        }
        if (p.Kind == OcgPromptKind.SelectUnselect)
        {
            if (p.Finishable && p.Cards.Count == 0) return p.Finish();
            return p.Cards.Count > 0 ? p.Pick(0) : p.Finish();
        }
        if (p.Kind == OcgPromptKind.EffectYesNo || p.Kind == OcgPromptKind.YesNo) return p.Yes();
        if (p.Kind == OcgPromptKind.Option) return p.Choose(0);
        if (p.Kind == OcgPromptKind.SelectChain) return p.Activatable.Count > 0 ? p.Chain(0) : p.Pass();
        return p.Pass();
    }

    [Test]
    public void AllExosisterAndCrysisterCardsSupported()
    {
        Init();
        uint[] eraIds =
        {
            39780, 39781, 39782, 39783,
            59780, 59781, 59782, 59783, 59784,
            79780, 79781, 79782, 99780, 99781,
            42104
        };
        foreach (uint id in eraIds)
            Assert.IsTrue(OcgDuelHost.Supports(id), "ERA/Original card unsupported: " + id);

        Assert.IsTrue(OcgLibrary.TryGetCard(59780, out var martha));
        Assert.AreNotEqual(0u, martha.type & OcgEraCards.TypeTuner, "59780 Martha must be Tuner");

        string ocgDir = Path.Combine(Directory.GetParent(UnityEngine.Application.dataPath).FullName, "Data", "Cards", "OCG");
        foreach (var c in OcgEraCards.ReadCatalogJson(Path.Combine(ocgDir, "Exosister.json")))
            Assert.IsTrue(OcgDuelHost.Supports((uint)c.id), $"OCG Exosister card {c.id} unsupported");
    }

    [Test]
    public void ExosisterLucifar_AwakenedQuickBanish_AndMaterialEvent()
    {
        string lua = @"
EraGenderTable={[37343995]=1,[16474916]=1,[42104]=1}
Debug.SetAIName('Bot')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Era.InstallMaterialEvents()
Debug.AddCard(37343995,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(16474916,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(42104,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(89631139,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        bool summoned = false, activated = false;
        var (board, hits) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!summoned)
                {
                    int sp = FindSp(p, 42104);
                    if (sp >= 0) { summoned = true; return p.SpSummon(sp); }
                }
                if (!activated)
                {
                    int act = FindAct(p, 42104);
                    if (act >= 0) { activated = true; return p.Activate(act); }
                }
                return null;
            }
            return DefaultSelect(p);
        });
        Assert.AreEqual(1, CountMZone(board.Players[0], 42104), "Lucifar Xyz Summoned");
        Assert.GreaterOrEqual(CountZone(board.Players[1].Removed, 89631139), 1, "Opponent monster banished by Awakened Lucifar");
        Assert.IsTrue(HasHit(hits, "duel:0:mat_exo_martha", out var hit), "mat_exo_martha fired for Martha -> Lucifar (42104)");
        Assert.AreEqual(37343995, hit.Doer);
        Assert.AreEqual(42104, hit.FirstTarget);
    }

    [Test]
    public void CrysisterElis_SearchSpell_AndBurn800WithAsmodeus()
    {
        string lua = @"
Debug.SetAIName('Bot')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(39780,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(79780,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(79781,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        bool summoned = false;
        var (board, _) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!summoned)
                {
                    int sm = FindSum(p, 39780);
                    if (sm >= 0) { summoned = true; return p.Summon(sm); }
                }
                return null;
            }
            return DefaultSelect(p);
        });
        Assert.IsTrue(CountZone(board.Players[0].Hand, 79781) > 0 || CountZone(board.Players[0].Hand, 79780) > 0, "Elis searched Spell");
        Assert.AreEqual(7200, board.Players[1].LP, "800 burn applied with Asmodeus in GY");
    }

    [Test]
    public void EvilSpiritAsmodeus_SpellMonster_Draw2_WithoutManifestEvent()
    {
        string lua = @"
EraGenderTable={[79780]=2,[39781]=1}
Debug.SetAIName('Bot')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(79780,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(39781,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(39782,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(39783,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        bool activated = false;
        var (board, hits) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!activated)
                {
                    int act = FindAct(p, 79780);
                    if (act >= 0) { activated = true; return p.Activate(act); }
                }
                return null;
            }
            return DefaultSelect(p);
        });
        Assert.AreEqual(1, CountMZone(board.Players[0], 79780), "Asmodeus Special Summoned as Monster");
        Assert.AreEqual(8800, board.Players[1].LP, "Opponent gained 800 LP");
        Assert.AreEqual(2, board.Players[0].Hand.Count, "Bottom-decked 1 and drew 2");
        Assert.IsFalse(HasHit(hits, "duel:79780:manifest", out _), "Asmodeus has no source action");
    }

    [Test]
    public void ExosisterPollution_XyzSummonsAwakenedMikailis_WithOverlayToken()
    {
        string lua = @"
EraGenderTable={[39780]=1,[39781]=1,[42741437]=1,[79780]=2}
Debug.SetAIName('Bot')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(79782,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(39780,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(39781,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(79780,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(42741437,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(89631139,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        bool pollAct = false, mikAct = false;
        var (board, hits) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!pollAct)
                {
                    int act = FindAct(p, 79782);
                    if (act >= 0) { pollAct = true; return p.Activate(act); }
                }
                if (!mikAct)
                {
                    int act = FindAct(p, 42741437);
                    if (act >= 0) { mikAct = true; return p.Activate(act); }
                }
                return null;
            }
            return DefaultSelect(p);
        });
        Assert.AreEqual(1, CountMZone(board.Players[0], 42741437), "Mikailis Xyz Summoned by Pollution");
        Assert.AreEqual(7200, board.Players[0].LP, "Paid 800 LP");
        Assert.GreaterOrEqual(CountZone(board.Players[1].Removed, 89631139), 1, "Awakened Mikailis banished opp monster");
        Assert.IsFalse(HasHit(hits, "duel:79782:pollute", out _), "Pollution has no source action");
    }

    [Test]
    public void CatharsisterMarfas_AltXyzOverKarmael_AndFaceDownBanish()
    {
        string lua = @"
Debug.SetAIName('Bot')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(77675029,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(59781,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(59782,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(59783,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(89631139,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        bool summoned = false, activated = false;
        var (board, _) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!summoned)
                {
                    int sp = FindSp(p, 59783);
                    if (sp >= 0) { summoned = true; return p.SpSummon(sp); }
                }
                if (!activated)
                {
                    int act = FindAct(p, 59783);
                    if (act >= 0) { activated = true; return p.Activate(act); }
                }
                return null;
            }
            return DefaultSelect(p);
        });
        Assert.AreEqual(1, CountMZone(board.Players[0], 59783), "Marfas Alt Xyz Summoned over Karmael");
        Assert.GreaterOrEqual(CountZone(board.Players[1].Removed, 89631139), 1, "Marfas banished opp monster face-down");
    }

    [Test]
    public void FiendsmithCrysister_AwakenedByEngraver_SummonsExosisterAndBanishes()
    {
        string lua = @"
EraGenderTable={[60764609]=2,[59784]=2,[16474916]=1}
Debug.SetAIName('Bot')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Era.InstallMaterialEvents()
Debug.AddCard(60764609,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(60764609,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
Debug.AddCard(59784,0,0,LOCATION_EXTRA,0,POS_FACEDOWN)
Debug.AddCard(16474916,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(89631139,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        bool summoned = false, activated = false;
        var (board, hits) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!summoned)
                {
                    int sp = FindSp(p, 59784);
                    if (sp >= 0) { summoned = true; return p.SpSummon(sp); }
                }
                if (!activated)
                {
                    int act = FindAct(p, 59784);
                    if (act >= 0) { activated = true; return p.Activate(act); }
                }
                return null;
            }
            return DefaultSelect(p);
        });
        Assert.AreEqual(1, CountMZone(board.Players[0], 59784), "Fiendsmith Crysister Xyz Summoned");
        Assert.AreEqual(1, CountMZone(board.Players[0], 16474916), "Summoned Exosister Elis from Deck");
        Assert.GreaterOrEqual(CountZone(board.Players[1].Removed, 89631139), 1, "Awakened Fiendsmith Crysister banished opp monster");
        Assert.IsTrue(HasHit(hits, "duel:0:mat_fiendsmith_crysister", out var hit), "mat_fiendsmith_crysister fired");
        Assert.AreEqual(60764609, hit.Doer);
    }

    [Test]
    public void ExosisterCrime_SendsMartha_SummonsFemaleSpellcasterAsCrysister()
    {
        string lua = @"
EraGenderTable={[37343995]=1,[16474916]=1,[79780]=2}
Debug.SetAIName('Bot')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(79781,0,0,LOCATION_HAND,0,POS_FACEUP)
Debug.AddCard(79780,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(37343995,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(16474916,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.ReloadFieldEnd()
";
        bool activated = false;
        var (board, hits) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!activated)
                {
                    int act = FindAct(p, 79781);
                    if (act >= 0) { activated = true; return p.Activate(act); }
                }
                return null;
            }
            return DefaultSelect(p);
        });
        Assert.GreaterOrEqual(CountZone(board.Players[0].Grave, 37343995), 1, "Martha sent to GY");
        Assert.AreEqual(1, CountMZone(board.Players[0], 16474916), "Exosister Elis Special Summoned");
        Assert.IsFalse(HasHit(hits, "duel:79781:corrupt", out _), "Crime has no source action");
    }

    [TestCase(false)]
    [TestCase(true)]
    public void CatharsisterElistella_CaptureSelectsOneRecipient(bool monster)
    {
        string lua = @"
EraGenderTable={[59781]=1,[79780]=2}
Debug.SetAIName('Bot')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(59781,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(79780,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.ReloadFieldEnd()
";
        if (monster)
            lua = lua.Replace("[79780]=2", "[16474916]=2").Replace("79780,0,0,LOCATION_GRAVE", "16474916,1,1,LOCATION_GRAVE");
        bool activated = false;
        var (board, hits) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!activated)
                {
                    int act = FindAct(p, 59781);
                    if (act >= 0) { activated = true; return p.Activate(act); }
                }
                return null;
            }
            return DefaultSelect(p);
        });
        if (monster)
        {
            Assert.AreEqual(1, CountSZone(board.Players[0], 16474916));
            Assert.IsTrue(HasHit(hits, "duel:59781:capture_target", out var target));
            Assert.AreEqual(16474916, target.FirstTarget);
            Assert.IsFalse(HasHit(hits, "duel:59781:capture", out _));
            return;
        }
        Assert.AreEqual(1, CountSZone(board.Players[0], 79780), "Asmodeus placed face-up in S/T Zone");
        Assert.IsTrue(HasHit(hits, "duel:59781:capture", out var hit), "Elistella capture event fired");
        Assert.AreEqual(59781, hit.Doer);
        Assert.AreEqual(59781, hit.FirstTarget);
        Assert.IsFalse(HasHit(hits, "duel:59781:capture_target", out _), "79780 is originally a Spell");
    }

    [Test]
    public void EvilSpiritReturn_PlacesFromGY_SpinsOpp_AndGYBanishRevives()
    {
        string lua = @"
EraGenderTable={[99780]=2}
Debug.SetAIName('Bot')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(99781,0,0,LOCATION_SZONE,0,POS_FACEDOWN)
Debug.AddCard(99780,0,0,LOCATION_GRAVE,0,POS_FACEUP)
Debug.AddCard(89631139,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        int stepAct = 0;
        var (board, hits) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                int act = FindAct(p, 99781);
                if (act >= 0 && stepAct < 2) { stepAct++; return p.Activate(act); }
                return null;
            }
            return DefaultSelect(p);
        });
        Assert.AreEqual(1, CountMZone(board.Players[0], 99780), "Marchosias revived from S/T Zone via Return GY effect");
        Assert.AreEqual(0, CountMZone(board.Players[1], 89631139), "Opponent monster spun to Deck");
        Assert.IsFalse(HasHit(hits, "duel:99781:feedback", out _), "Return has no source action");
    }

    [Test]
    public void EvilSpiritMarchosias_TrapMonster_WithoutManifestEvent()
    {
        string lua = @"
EraGenderTable={[99780]=2,[39780]=1}
Debug.SetAIName('Bot')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard(99780,0,0,LOCATION_SZONE,0,POS_FACEDOWN)
Debug.AddCard(39780,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
";
        bool activated = false;
        var (board, hits) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!activated)
                {
                    int act = FindAct(p, 99780);
                    if (act >= 0) { activated = true; return p.Activate(act); }
                }
                return null;
            }
            return DefaultSelect(p);
        });
        Assert.AreEqual(1, CountMZone(board.Players[0], 99780), "Marchosias Special Summoned as Monster");
        Assert.AreEqual(8800, board.Players[1].LP, "Opponent gained 800 LP");
        Assert.IsFalse(HasHit(hits, "duel:99780:manifest", out _), "Marchosias has no source action");
    }

    [Test]
    public void CatharsisterElistella_AndSophirene_ServiceAndCapturePolarity()
    {
        Init();
        foreach (int sister in new[] { 59781, 59782 })
        foreach (string stage in new[] { "capture", "service" })
        {
            EraEventChecks.AssertDuelNotifyMatchesComPolarity($"duel:{sister}:{stage}", sister, sister);
            EraEventChecks.AssertDuelNotifyMatchesComPolarity($"duel:{sister}:{stage}_target", sister, 16474916);
        }
    }
}
