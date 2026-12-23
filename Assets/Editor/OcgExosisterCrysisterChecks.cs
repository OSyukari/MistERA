using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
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
        Assert.IsTrue(HasHit(hits, "duel:59784:summon", out var summonHit), "Awakened 59784 fires summon event");
        Assert.AreEqual(59784, summonHit.Doer);
        Assert.AreEqual(16474916, summonHit.FirstTarget);
    }

    [Test]
    public void FiendsmithCrysister_Unawakened_SummonsWithoutTriggerOrBanish()
    {
        string lua = @"
EraGenderTable={[59784]=2,[16474916]=1}
Debug.SetAIName('Bot')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local xyz=Debug.AddCard(59784,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(16474916,0,0,LOCATION_DECK,0,POS_FACEDOWN)
Debug.AddCard(89631139,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.ReloadFieldEnd()
local e=Effect.GlobalEffect()
e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
e:SetCode(EVENT_ADJUST)
e:SetOperation(function(ev)
    ev:Reset()
    Era.AddXyzMaterial(xyz,0,1)
end)
Duel.RegisterEffect(e,0)
";
        bool activated = false;
        var (board, hits) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!activated)
                {
                    int act = FindAct(p, 59784);
                    if (act >= 0) { activated = true; return p.Activate(act); }
                }
                return null;
            }
            return DefaultSelect(p);
        });
        Assert.AreEqual(1, CountMZone(board.Players[0], 16474916), "Unawakened 59784 still summons Exosister Elis");
        Assert.AreEqual(1, CountMZone(board.Players[1], 89631139), "Unawakened 59784 does not banish opp monster");
        Assert.IsFalse(HasHit(hits, "duel:59784:summon", out _), "Unawakened 59784 must not fire summon event (JP L157 MZ_条達)");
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
        {
            foreach (string stage in new[] { "capture", "service", "endPhase" })
                EraEventChecks.AssertDuelNotifyMatchesComPolarity($"duel:{sister}:{stage}", sister, sister);
            foreach (string stage in new[] { "capture", "service" })
                EraEventChecks.AssertDuelNotifyMatchesComPolarity($"duel:{sister}:{stage}_target", sister, 16474916);
        }
        EraEventChecks.AssertDuelNotifyMatchesComPolarity("duel:59784:summon", 59784, 16474916);
    }

    [TestCase(59781)]
    [TestCase(59782)]
    public void Catharsister_AttackAndEndPhase_FireTriggers(int cardId)
    {
        string lua = $@"
EraGenderTable={{[{cardId}]=1}}
Debug.SetAIName('Bot')
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
Debug.AddCard({cardId},0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(89631139,1,1,LOCATION_MZONE,0,POS_FACEUP_DEFENSE)
Debug.ReloadFieldEnd()
";
        bool enteredBp = false, attacked = false, ended = false;
        var (_, hits) = RunScenario(lua, (p, i) =>
        {
            if (p.Kind == OcgPromptKind.IdleCommand)
            {
                if (!enteredBp && p.CanBattlePhase) { enteredBp = true; return p.BattlePhase(); }
                if (!ended && p.CanEndPhase) { ended = true; return p.EndPhase(); }
                return null;
            }
            if (p.Kind == OcgPromptKind.BattleCommand)
            {
                if (!attacked && p.Attackers.Count > 0) { attacked = true; return p.Attack(0); }
                if (p.CanEndPhase) { ended = true; return p.EndPhase(); }
                return p.Main2();
            }
            return DefaultSelect(p);
        });
        Assert.IsTrue(HasHit(hits, $"duel:{cardId}:attack", out var atkHit), $"{cardId} attack flavor trigger fired");
        Assert.AreEqual(cardId, atkHit.FirstTarget);
        Assert.IsTrue(HasHit(hits, $"duel:{cardId}:endPhase", out var epHit), $"{cardId} endPhase erosion trigger fired");
        Assert.AreEqual(cardId, epHit.FirstTarget);
    }

    [Test]
    public void Catharsister_ExpandCompositeTargets_HandlesBothOneAndZeroSisters()
    {
        var a = new Character_Trainable { FirstName = "Elis" };
        var b = new Character_Trainable { FirstName = "Stella" };

        // Both sisters present
        var scopes2 = new Dictionary<string, List<Character_Trainable>> { ["duelTargets"] = new List<Character_Trainable> { a, b } };
        var values2 = new Dictionary<string, List<string>>();
        Assert.IsTrue(EraDuelEvents.ExpandCompositeTargets(59781, scopes2, values2, null));
        Assert.AreSame(a, scopes2["duelTargets"][0]);
        Assert.AreSame(b, scopes2["duelSister2"][0]);
        Assert.AreEqual("1", values2["hasSecondSister"][0]);

        // Only one sister present
        var scopes1 = new Dictionary<string, List<Character_Trainable>> { ["duelTargets"] = new List<Character_Trainable> { b } };
        var values1 = new Dictionary<string, List<string>>();
        Assert.IsTrue(EraDuelEvents.ExpandCompositeTargets(59781, scopes1, values1, null));
        Assert.AreSame(b, scopes1["duelTargets"][0]);
        Assert.AreEqual(0, scopes1["duelSister2"].Count);
        Assert.AreEqual("0", values1["hasSecondSister"][0]);

        // No eligible sister
        var scopes0 = new Dictionary<string, List<Character_Trainable>> { ["duelTargets"] = new List<Character_Trainable>() };
        var values0 = new Dictionary<string, List<string>>();
        Assert.IsFalse(EraDuelEvents.ExpandCompositeTargets(59781, scopes0, values0, null));
    }

    [Test]
    public void Crysisters_AllRoutes_NarrationStructureAndLocalization()
    {
        string root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        string evDir = Path.Combine(root, "Mods", "OcgScriptsEra", "Events", "Sex", "EraDuel_nsfw");
        var evDoc = JObject.Parse(File.ReadAllText(Path.Combine(evDir, "EraCrysisters_Events.json")));
        var locDoc = JObject.Parse(File.ReadAllText(Path.Combine(evDir, "EraCrysisters_Events_loc.json")));
        var zh = ((JObject)locDoc["Dictionary"]["Entries"]["zh-cn"]).Properties().ToDictionary(p => p.Name, p => (string)p.Value);
        var en = ((JObject)locDoc["Dictionary"]["Entries"]["en-us"]).Properties().ToDictionary(p => p.Name, p => (string)p.Value);

        CollectionAssert.AreEquivalent(zh.Keys, en.Keys, "zh-cn and en-us must have identical key sets");

        var events = ((JArray)evDoc["Events"]["list"]).Cast<JObject>().ToDictionary(e => (string)e["ID"]);
        Assert.AreEqual(13, events.Count, "Expected 13 Crysisters event definitions");

        var referencedKeys = new HashSet<string>();
        foreach (var ev in events.Values)
            foreach (var entry in ((JArray)ev["events"]).Cast<JObject>())
            {
                string line = (string)entry["line"];
                if (!string.IsNullOrEmpty(line)) referencedKeys.Add(line);
            }
        CollectionAssert.AreEquivalent(referencedKeys, zh.Keys, "No missing or unused localization keys in EraCrysisters_Events_loc.json");

        var kana = new Regex(@"[\u3040-\u309F\u30A0-\u30FF]");
        var placeholder = new Regex(@"\$[A-Za-z0-9_.]+\$");
        foreach (string key in referencedKeys)
        {
            Assert.IsFalse(string.IsNullOrWhiteSpace(zh[key]), $"Empty zh-cn for {key}");
            Assert.IsFalse(string.IsNullOrWhiteSpace(en[key]), $"Empty en-us for {key}");
            Assert.IsFalse(kana.IsMatch(zh[key]), $"Residual Japanese kana in zh-cn {key}: {zh[key]}");
            var zhVars = placeholder.Matches(zh[key]).Cast<Match>().Select(m => m.Value).OrderBy(x => x).ToList();
            var enVars = placeholder.Matches(en[key]).Cast<Match>().Select(m => m.Value).OrderBy(x => x).ToList();
            CollectionAssert.AreEqual(zhVars, enVars, $"Placeholder mismatch in {key}");
        }

        // Verify both-sister composite routes (capture, service, endPhase on 59781 & 59782)
        foreach (var (id, com) in new[] {
            ("EraDuel_59781_capture", "com_sex_eraduel_full_assault"),
            ("EraDuel_59781_service", "com_sex_eraduel_full_caress"),
            ("EraDuel_59781_endPhase", "com_sex_eraduel_full_caress"),
            ("EraDuel_59782_capture", "com_sex_eraduel_full_assault"),
            ("EraDuel_59782_service", "com_sex_eraduel_full_caress"),
            ("EraDuel_59782_endPhase", "com_sex_eraduel_full_caress")
        })
        {
            var ev = events[id];
            Assert.AreEqual(2, ((JArray)ev["TargetValidators"]).Count, id + " binds receiver and optional receiver2");
            var nodes = ((JArray)ev["events"]).Cast<JObject>().ToDictionary(n => (string)n["label"]);
            var opt1 = (JObject)nodes["resolve"]["options"][0];
            Assert.AreEqual("receiver", (string)opt1["apPreviews"][0]["doer"], id);
            Assert.AreEqual(com, (string)opt1["apPreviews"][0]["com"], id);
            Assert.AreEqual(5, ((JArray)opt1["apSegmentLines"]).Count, id);
            Assert.AreEqual(15, (int)opt1["apPreviews"][0]["repeat"], id);
            if (id.EndsWith("_capture", StringComparison.Ordinal))
            {
                Assert.AreEqual("check_second", (string)opt1["apSuccessLabel"], id);
                Assert.AreEqual("check_second", (string)opt1["apFailureLabel"], id);
            }
            else
            {
                Assert.IsTrue((bool?)opt1["apSilent"] == true, id + " silent AP");
                Assert.AreEqual("desc", (string)opt1["apSuccessLabel"], id);
                Assert.AreEqual("desc", (string)opt1["apFailureLabel"], id);
                Assert.AreEqual("resolve", (string)nodes["desc"]["UISpec"]?["portraitFromAP"], id);
                Assert.AreEqual("flush", (string)nodes["desc"]["nextEntryLabel"], id);
                Assert.IsTrue(nodes["flush"]["Results"].Any(r => (string)r["Type"] == "FlushAPReport" && (string)r["arguments"][0] == "resolve"), id + " FlushAPReport");
                Assert.AreEqual("check_second", (string)nodes["flush"]["nextEntryLabel"], id);
            }
            var opt2 = (JObject)nodes["resolve2"]["options"][0];
            Assert.AreEqual("receiver2", (string)opt2["apPreviews"][0]["doer"], id);
            Assert.AreEqual(com, (string)opt2["apPreviews"][0]["com"], id);
            Assert.AreEqual(5, ((JArray)opt2["apSegmentLines"]).Count, id);
            Assert.AreEqual(15, (int)opt2["apPreviews"][0]["repeat"], id);
            Assert.AreEqual("completed", (string)opt2["apSuccessLabel"], id);
            Assert.AreEqual("completed", (string)opt2["apFailureLabel"], id);
        }

        // Verify service and service_target routes always reach combined 2-line weapon closing
        foreach (var (id, closeKey) in new[] {
            ("EraDuel_59781_service", "ed_59781_service_L288"),
            ("EraDuel_59781_service_target", "ed_59781_service_target_L300"),
            ("EraDuel_59782_service", "ed_59782_service_L279"),
            ("EraDuel_59782_service_target", "ed_59782_service_target_L291")
        })
        {
            var nodes = ((JArray)events[id]["events"]).Cast<JObject>().ToDictionary(n => (string)n["label"]);
            Assert.AreEqual(closeKey, (string)nodes["completed"]["line"], id);
            Assert.AreEqual("finish", (string)nodes["completed"]["nextEntryLabel"], id);
            Assert.AreEqual(2, zh[closeKey].Split('\n').Length, id + " zh-cn closing combines 2 lines");
            Assert.AreEqual(2, en[closeKey].Split('\n').Length, id + " en-us closing combines 2 lines");
            Assert.IsTrue((bool)nodes["finish"]["isLast"], id);
        }

        // Verify flavor-only attack routes (0 AP calls, 2-line combined cue)
        foreach (var (id, lineKey) in new[] {
            ("EraDuel_59781_attack", "ed_59781_attack_L323"),
            ("EraDuel_59782_attack", "ed_59782_attack_L309")
        })
        {
            var nodes = ((JArray)events[id]["events"]).Cast<JObject>().ToDictionary(n => (string)n["label"]);
            Assert.AreEqual(lineKey, (string)nodes["start"]["line"], id);
            Assert.AreEqual("finish", (string)nodes["start"]["nextEntryLabel"], id);
            Assert.AreEqual(2, zh[lineKey].Split('\n').Length, id + " zh-cn attack combines 2 lines");
            Assert.AreEqual(2, en[lineKey].Split('\n').Length, id + " en-us attack combines 2 lines");
            Assert.IsTrue((bool)nodes["finish"]["isLast"], id);
        }

        // Verify capture_target routes
        foreach (string id in new[] { "EraDuel_59781_capture_target", "EraDuel_59782_capture_target" })
        {
            var nodes = ((JArray)events[id]["events"]).Cast<JObject>().ToDictionary(n => (string)n["label"]);
            var apOpt = (JObject)nodes["resolve"]["options"][0];
            Assert.AreEqual("com_sex_eraduel_full_caress", (string)apOpt["apPreviews"][0]["com"], id);
            Assert.AreEqual(5, ((JArray)apOpt["apSegmentLines"]).Count, id);
            Assert.AreEqual(15, (int)apOpt["apPreviews"][0]["repeat"], id);
        }

        // Verify 59784_summon route
        {
            var nodes = ((JArray)events["EraDuel_59784_summon"]["events"]).Cast<JObject>().ToDictionary(n => (string)n["label"]);
            var apOpt = (JObject)nodes["resolve"]["options"][0];
            var preview = (JObject)apOpt["apPreviews"][0];
            Assert.AreEqual("com_sex_P_doggy", (string)preview["com"]);
            Assert.AreEqual(4, ((JArray)apOpt["apSegmentLines"]).Count, "59784 intensity 400 -> 4 segments");
            Assert.AreEqual(12, (int)preview["repeat"], "59784 repeat = 12");
            Assert.IsTrue((bool)preview["autoUndress"]);
            Assert.IsTrue((bool)preview["allowUpgrade"]);
        }
    }
}
