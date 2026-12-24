using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public class OcgPhallicismChecks
{
    static readonly string Root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
    static readonly string Mod = Path.Combine(Root, "Mods", "OcgScriptsEra");
    static readonly string OcgMod = Path.Combine(Root, "Mods", "OcgScripts");

    static void WithCatalog(Action check)
    {
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "Generic.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "SkyStriker.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "Staples.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(OcgMod, "Cards", "OCG", "TournamentPool.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraGeneric.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraPhallicism.json")));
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
EraGenderTable={[59900]=1,[59901]=1,[59902]=1,[59903]=1,[59904]=2,[159904]=2,[59909]=1,[59910]=1,[59911]=1,[14558127]=1}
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
local function fort(seq,ct)
  local c=Debug.AddCard(59904,0,0,LOCATION_SZONE,seq or 0,POS_FACEUP,true)
  local e=Effect.CreateEffect(c)
  e:SetCode(EFFECT_CHANGE_TYPE)
  e:SetType(EFFECT_TYPE_SINGLE)
  e:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
  e:SetReset(RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET)
  e:SetValue(TYPE_SPELL+TYPE_CONTINUOUS)
  c:RegisterEffect(e)
  if ct and ct>0 then c:AddCounter(COUNTER_FAITH or 0x1e0c,ct) end
  return c
end
local function slave(id,seq)
  local c=Debug.AddCard(id,1,0,LOCATION_SZONE,seq,POS_FACEUP,true)
  local e=Effect.CreateEffect(c)
  e:SetCode(EFFECT_CHANGE_TYPE)
  e:SetType(EFFECT_TYPE_SINGLE)
  e:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
  e:SetReset(RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET)
  e:SetValue(TYPE_SPELL+TYPE_CONTINUOUS)
  c:RegisterEffect(e)
  c:RegisterFlagEffect(ERA_FLAG_PHA_SLAVE or 0xe0fa,RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET,0,1)
  return c
end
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

    static OcgReply End(OcgPrompt p) => p.EndPhase();

    static OcgPlayerBoard[] Play(string setup, Func<OcgPrompt, OcgReply>[] commands,
        uint trigger = 0, uint pick = 0, string[] notices = null, string verify = null,
        bool yes = true, int optionIndex = 0)
    {
        const string name = "phallicism_scenario.lua";
        var board = new OcgBoard();
        var received = new List<string>();
        WithCatalog(() =>
        {
            OcgLibrary.SetVirtualScript(name, Setup + setup + "\nDebug.ReloadFieldEnd()");
            try
            {
                using var duel = OcgDuel.Create(59900);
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
                                else if (command > 0 && trigger != 0 && p.Activatable.Exists(a => a.Card.Code == trigger))
                                    duel.Respond(p.Chain(p.Activatable.FindIndex(a => a.Card.Code == trigger)));
                                else duel.Respond(p.Pass());
                            }
                            else if (p.Kind == OcgPromptKind.YesNo || p.Kind == OcgPromptKind.EffectYesNo)
                                duel.Respond(yes ? p.Yes() : p.No());
                            else if (p.Kind == OcgPromptKind.Option)
                                duel.Respond(p.Choose(Math.Min(optionIndex, p.Values.Count - 1)));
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
    public void ManuaSearchesBlowAndBlowPlacesSacredPhallus()
    {
        var b = Play("h(59900) d(59901) ex(59904)",
            new[] { Activate(59900), Activate(59901), Activate(59900), Activate(59901) },
            notices: new[] { "duel:59901:summon_fortress" },
            verify: @"local fc=Duel.GetFieldCard(0,LOCATION_SZONE,0)
assert(fc and fc:IsCode(59904) and fc:IsType(TYPE_SPELL+TYPE_CONTINUOUS))");
        Assert.IsTrue(b[0].MZone.Any(c => c != null && c.Code == 59900));
        Assert.IsTrue(b[0].MZone.Any(c => c != null && c.Code == 59901));
    }

    [Test]
    public void IzuriSearchesAndSeraphProtectsSacredPhallusAndRevives()
    {
        var b1 = Play("h(59902) d(79910)", new[] { Activate(59902) });
        Assert.IsTrue(b1[0].Hand.Any(c => c.Code == 79910));

        var b2 = Play("fort(0,0) h(59903) h(5318639) g(59900)",
            new[] { Activate(5318639) }, yes: true,
            verify: @"local fc=Duel.GetFieldCard(0,LOCATION_SZONE,0)
assert(fc and fc:IsCode(59904))");
        Assert.IsTrue(b2[0].Grave.Any(c => c.Code == 59903));

        var b3 = Play("g(59903) g(59900) h(79910)", new[] { Activate(59903) }, yes: true);
        Assert.IsTrue(b3[0].MZone.Any(c => c != null && c.Code == 59903));
        Assert.IsTrue(b3[0].Hand.Any(c => c.Code == 59900));
        Assert.IsTrue(b3[0].Removed.Any(c => c.Code == 79910));
    }

    [Test]
    public void SacredPhallusEnslavesBurnsAndAwakensIntoBreedThemAll()
    {
        var b = Play("fort(0,1) m(14558127,0,1) h(79910) d(59900) slave(14558127,1) slave(14558127,2) slave(14558127,3) d(14558127,1)",
            new Func<OcgPrompt, OcgReply>[] { Activate(79910), Activate(59904), End },
            yes: true,
            verify: @"local aw=Duel.GetFieldCard(0,LOCATION_MZONE,0)
assert(aw and aw:IsCode(159904) and aw:GetDefense()==4000)");
        // 1 initial + 1 from 79910 - 1 for enslave + 4 slaves in EP = 5 counters -> 500 damage
        Assert.AreEqual(7500, b[1].LP);
        Assert.IsTrue(b[0].Extra.Any(c => c.Code == 59904));
    }

    [Test]
    public void QuickEffectsHandleBonusServiceAndAwakenedBoth()
    {
        // Bonus branch (optionIndex 0): 59900 banishes opponent monster
        var b1 = Play("fort(0,0) m(59900,0) m(14558127,0,1)",
            new[] { Activate(59900) }, optionIndex: 0,
            notices: new[] { "duel:59900:service" });
        Assert.IsTrue(b1[1].Removed.Any(c => c.Code == 14558127));
        Assert.AreEqual(8000, b1[1].LP);

        // Service branch (optionIndex 1): 59901 inflicts 100 damage and places 1 Faith Counter
        var b2 = Play("fort(0,0) m(59901,0) s(79910,0,1)",
            new[] { Activate(59901) }, optionIndex: 1,
            notices: new[] { "duel:59901:service" },
            verify: @"local fc=Duel.GetFieldCard(0,LOCATION_SZONE,0)
assert(fc and fc:GetCounter(COUNTER_FAITH or 0x1e0c)==1)");
        Assert.AreEqual(7900, b2[1].LP);

        // Awakened (159904 in MZone): 59902 applies BOTH hand banish and 100 damage
        var b3 = Play("m(159904,0) m(59902,1) h(14558127,1) h(23434538,1)",
            new[] { Activate(59902) },
            notices: new[] { "duel:59902:service" });
        Assert.AreEqual(7900, b3[1].LP);
        Assert.AreEqual(2, b3[1].Removed.Count);
    }

    [Test]
    public void LinkMonstersIskMahamenaAndRectumWork()
    {
        // Isk Link-1 summons opponent hand Female negated
        Play("m(59900,0) ex(59911) h(14558127,1)",
            new[] { SpSummon(59911) }, trigger: 59911,
            verify: @"local opp=Duel.GetFieldCard(1,LOCATION_MZONE,0)
assert(opp and opp:IsCode(14558127) and opp:IsDisabled())");

        // Mahamena ② revives 2 Phallicism monsters on Service branch
        var b2 = Play("fort(0,0) m(59909,0) g(59900) g(59901)",
            new[] { Activate(59909) }, optionIndex: 1,
            notices: new[] { "duel:59909:service" });
        Assert.IsTrue(b2[0].MZone.Any(c => c != null && c.Code == 59900));
        Assert.IsTrue(b2[0].MZone.Any(c => c != null && c.Code == 59901));

        // Rectum ② searches a Spell on Bonus branch
        var b3 = Play("fort(0,0) m(59910,0) g(59900) g(59901) d(79910)",
            new[] { Activate(59910) }, optionIndex: 0,
            notices: new[] { "duel:59910:service" });
        Assert.IsTrue(b3[0].Hand.Any(c => c.Code == 79910));
    }

    [Test]
    public void SpellsAndTrapsResolveFaithfully()
    {
        // 79911 Temptation draws 2 and GY effect sends opp EX Female + adds 2 counters
        var b1 = Play("fort(0,0) h(79911) h(59900) d(59901) d(59902) d(14558127,1) ex(59911,1)",
            new[] { Activate(79911), Activate(79911) },
            verify: @"local fc=Duel.GetFieldCard(0,LOCATION_SZONE,0)
assert(fc and fc:GetCounter(COUNTER_FAITH or 0x1e0c)>=3)");
        Assert.IsTrue(b1[1].Hand.Any(c => c.Code == 14558127));
        Assert.IsTrue(b1[1].Grave.Any(c => c.Code == 59911));

        // 99320 Protection activates and fires protect notice, GY negates opp monster
        var b2 = Play("s(99320,0) h(59900) d(59901) m(14558127,0,1)",
            new[] { Activate(99320), Activate(99320) }, yes: true,
            notices: new[] { "duel:99320:protect" },
            verify: @"local opp=Duel.GetFieldCard(1,LOCATION_MZONE,0)
assert(opp and opp:IsDisabled())");
        Assert.IsTrue(b2[0].Removed.Any(c => c.Code == 99320));

        // 99321 Baptism enslaves opponent Female monster and fires baptism notice
        var b3 = Play("s(99321,0) m(14558127,0,1)",
            new[] { Activate(99321) }, yes: false,
            notices: new[] { "duel:99321:baptism" },
            verify: @"local sl=Duel.GetFieldCard(0,LOCATION_SZONE,1)
assert(sl and sl:IsCode(14558127) and sl:GetFlagEffect(ERA_FLAG_PHA_SLAVE or 0xe0fa)>0)");
        Assert.IsTrue(b3[0].Grave.Any(c => c.Code == 99321));
    }

    [Test]
    public void PresetDeckHasValidSize()
    {
        string path = Path.Combine(Mod, "Presets", "Decks", "ERAOCG", "EraPhallicism.json");
        Assert.IsTrue(File.Exists(path), "Missing preset deck: " + path);
        var root = JObject.Parse(File.ReadAllText(path));
        int mainCount = root["main"].Sum(x => (int)x["copies"]);
        int extraCount = root["extra"].Sum(x => (int)x["copies"]);
        EraCatalogChecks.CheckPresetSize(mainCount, extraCount, "EraPhallicism");
    }
}
