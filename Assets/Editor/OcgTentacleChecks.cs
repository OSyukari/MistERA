using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public static class OcgTentacleChecks
{
    static readonly string Root = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, ".."));
    static readonly string Mod = Path.Combine(Root, "Mods", "OcgScriptsEra");

    static void WithScripts(Action check)
    {
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        foreach (string module in new[] { "EraTentacle", "EraSlaveTokens" })
            OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", module + ".json")));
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

    // Probe the registered core effects and their filters in a live field. This catches
    // missing scripts even when the catalog contains a valid row and empty abilities.
    [Test]
    public static void TentacleCardsAndSeedbedLifecycle()
    {
        const string setup = @"
EraGenderTable={[39704]=1,[39705]=2,[59700]=1,[59702]=1}
Debug.ReloadFieldBegin(DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local cards={}
local function put(code,zone,seq,pos)
    local c=Debug.AddCard(code,0,0,zone,seq or 0,pos or POS_FACEDOWN)
    cards[code]=c
    return c
end
local guardian=put(39701,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
local hypno=put(39705,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
local princess=put(39704,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
local fallen=put(59700,LOCATION_MZONE,3,POS_FACEUP_ATTACK)
local palace=put(99700,LOCATION_SZONE,5,POS_FACEUP)
local bedroom=Debug.AddCard(79940,1,1,LOCATION_SZONE,5,POS_FACEUP)
local trap=Debug.AddCard(99703,0,0,LOCATION_SZONE,4,POS_FACEUP)
Debug.AddCard(39706,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
Debug.AddCard(39707,1,1,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
local spawn={}
for i=1,3 do spawn[i]=Debug.AddCard(79941,0,0,LOCATION_SZONE,i-1,POS_FACEUP) end
local vine=put(199700,LOCATION_HAND)
for _,id in ipairs({39700,39702,39703,39706,39707,39930,39931,79770,79771,79940,79941,99701,99702,99703,99830,99831}) do
    put(id,LOCATION_DECK)
end
for _,id in ipairs({59701,59702,59704,59705,59930,59931,59932}) do put(id,LOCATION_EXTRA) end
Debug.ReloadFieldEnd()
local e=Effect.GlobalEffect()
e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
e:SetCode(EVENT_ADJUST)
e:SetOperation(function(e,tp)
    e:Reset()
    local T=Era.Tentacle
    for id,c in pairs(cards) do
        assert(T.card(c),'missing Tentacle setcode '..id)
        assert(_G['c'..id] and _G['c'..id].initial_effect,'missing script '..id)
    end
    assert(T.palace(0) and not T.palace(1),'99700 field scope, Bedroom at 50 births')
    assert(T.palace(1),'79940 must become Palace after birth 51')
    assert(palace:IsType(TYPE_QUICKPLAY) and palace:IsType(TYPE_FIELD),'99700 quick Field Spell')
    assert(palace:IsHasEffect(EFFECT_INDESTRUCTABLE),'39701 protection')
    assert(hypno:IsHasEffect(EFFECT_INDESTRUCTABLE_BATTLE),'39705 battle immunity')
    assert(Era.IsSeedbed(princess) and Era.IsSeedbed(fallen) and not Era.IsSeedbed(cards[59702]),'printed Seedbeds')
    assert(c39700.search(cards[99701]) and not c39700.search(princess),'39700 search')
    assert(c39701.trap(cards[99702]) and not c39701.trap(cards[79770]),'39701 trap search')
    assert(c39703.filter(cards[39702]) and not c39703.filter(cards[39703]),'39703 exclusion')
    assert(not c39704.filter(princess) and c39704.filter(cards[39706]),'39704 mill')
    assert(c39706.host(fallen,200) and not c39706.host(princess,200),'39706 DEF limit')
    assert(c39707.spell(cards[99703]) and not c39707.spell(cards[39702]),'39707 recovery')
    assert(Era.FemaleFilter(princess) and not Era.FemaleFilter(hypno),'39702 gender filter')
    assert(c59704.alt(fallen) and not c59704.alt(princess),'59704 alternative material')
    assert(cards[59705]:IsType(TYPE_LINK) and cards[59705]:GetLink()==3,'59705 Link rating')
    assert(c59702.victim(hypno) and c59702.victim(princess),'59702 gendered opponents')
    assert(not Era.IsSeedbed(hypno) and Era.MarkSeedbed(hypno),'mark dynamic Seedbed')
    assert(Era.IsSeedbed(hypno) and c59701.mat(hypno) and c79771.mat(hypno),'Seedbed costs')
    assert(c99831.filter(hypno) and not c99831.filter(guardian),'99831 cost')
    assert(c79770.toDeck(cards[39707]),'79770 recycling')
    assert(c79771.mat(princess),'79771 printed Seedbed')
    assert(c39930.filter(guardian,0),'39930 field cost')
    assert(c59930.search(cards[79941]) and T.young(cards[79941]),'59930 Spawn search')
    for n=3,0,-1 do
        for _,id in ipairs({59930,59931,59932}) do
            assert(cards[id]:IsType(TYPE_FUSION) and cards[id]:IsSpecialSummonable(SUMMON_TYPE_FUSION)==(n>=id-59929),
                'contact '..id..' with '..n..' Spawn')
        end
        if n>0 then
            assert(c99830.filter(spawn[n]) and c99831.filter(spawn[n]),'Spawn costs')
            Duel.SendtoGrave(spawn[n],REASON_COST)
            assert(T.sent(e,0,Group.FromCards(spawn[n])),'39931 and 79940 recognize used Spawn')
        end
    end
    for _,id in ipairs({79770,79771,79940,79941,99700,99701,99702,99703,99830,99831}) do
        assert(cards[id]:GetActivateEffect(),'activation '..id)
    end
    assert(not c99830.filter(princess),'99830 rejects ordinary Seedbeds')
    assert(not T.sent(e,0,Group.FromCards(guardian)),'39931 ignores unrelated cards')
    assert(vine:IsType(TYPE_NORMAL) and not vine:IsType(TYPE_TOKEN),'199700 persistent Normal')
    Duel.SendtoGrave(hypno,REASON_EFFECT)
    assert(not Era.IsSeedbed(hypno),'temporary Seedbed cleared on leaving')
    Duel.SendtoGrave(vine,REASON_EFFECT)
    assert(vine:IsLocation(LOCATION_GRAVE),'199700 persists in GY')
    assert(fallen:GetAttack()==200 and fallen:GetDefense()==0,'99700 grants 100 ATK each for Hypno and Vine')
    Era.AddXyzMaterial(fallen,0,3)
    assert(fallen:GetAttack()==1100 and fallen:GetDefense()==900,'59700 material scaling stacks with Palace')
    trap:CancelToGrave(false)
    assert(not trap:IsAbleToHand(),'activating Trap is marked for GY')
    c99703.recover(trap,0)
    assert(trap:IsLocation(LOCATION_HAND),'99703 returns with two opposing monsters')
    Stage.Notify('tentacle_ok',0)
end)
Duel.RegisterEffect(e,0)
aux.BeginPuzzle()";
        WithScripts(() =>
        {
            const string name = "tentacle_cards_checks.lua";
            OcgLibrary.SetVirtualScript(name, setup);
            bool done = false;
            try
            {
                using var duel = OcgDuel.Create(39704);
                int births = 50;
                duel.EraSource = (key, player, code) => key == "tentacle_births" && player == 1 ? births++ : 0;
                Assert.IsTrue(duel.LoadScript(name));
                duel.Start();
                var values = new List<int>();
                for (int i = 0; i < 80 && !done && !duel.Ended; i++)
                {
                    duel.Process();
                    var b = duel.Buffer;
                    for (int o = 0; o < duel.Length;)
                    {
                        int len = OcgMsg.Length(b, o);
                        if (len <= 0) break;
                        if (b[o] == OcgMsg.StageNotify && OcgStage.ReadNotify(b, o, out _, values) == "tentacle_ok") done = true;
                        if (OcgPrompt.IsPrompt(b[o]))
                        {
                            var prompt = new OcgPrompt();
                            prompt.Parse(b, o);
                            Assert.AreEqual(OcgPromptKind.YesNo, prompt.Kind, "99703 recovery choice");
                            duel.Respond(prompt.Yes());
                        }
                        o += len;
                    }
                }
            }
            finally { OcgLibrary.RemoveVirtualScript(name); }
            Assert.IsTrue(done, "Tentacle field assertions must run to completion");
        });
    }

    [Test]
    public static void BirthCountPersistsAndOnlyDeliveryTriggersQualify()
    {
        Assert.IsNull(EraDuelEvents.TentacleBirthScope(79941,"incubate"));
        Assert.IsNull(EraDuelEvents.TentacleBirthScope(79940,"nest"));
        Assert.AreEqual("duelOwner",EraDuelEvents.TentacleBirthScope(79941,"hatch"));
        Assert.AreEqual("duelOwner",EraDuelEvents.TentacleBirthScope(99831,"wall_owner"));
        Assert.AreEqual("duelTargets",EraDuelEvents.TentacleBirthScope(99831,"tentacle_wall"));
        foreach (int id in new[] {59930,59931,59932})
            Assert.AreEqual("duelOwner",EraDuelEvents.TentacleBirthScope(id,"contact"));
        var actor = UnityEngine.ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            Assert.AreEqual(0, actor.tentacleBirths);
            Newtonsoft.Json.JsonConvert.PopulateObject("{\"tentacleBirths\":51}", actor);
            Assert.AreEqual(51, actor.tentacleBirths);
        }
        finally { UnityEngine.Object.DestroyImmediate(actor); }
    }

    [Test]
    public static void TentaclePresetAndEventRoles()
    {
        WithScripts(() =>
        {
            EraEventChecks.AssertDuelNotifyMatchesComPolarity("duel:39703:capture_stork", 39703, 39704);
            EraEventChecks.AssertDuelNotifyMatchesComPolarity("duel:39705:hypno_oral", 39705, 39704);
            var preset = JObject.Parse(File.ReadAllText(Path.Combine(Mod, "Presets", "Decks", "ERAOCG", "EraTentacle.json")));
            uint[] Read(string section) => preset[section].SelectMany(row => Enumerable.Repeat((uint)row["id"], (int)row["copies"])).ToArray();
            var main = Read("main");
            var extra = Read("extra");
            EraCatalogChecks.CheckPresetSize(main.Length, extra.Length, "EraTentacle");
            var all = main.Concat(extra).Distinct().ToArray();
            var required = OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraTentacle.json"))
                .Where(c => c.type != "Token").Select(c => (uint)c.id);
            CollectionAssert.IsSubsetOf(required, all, "EraTentacle preset must include all non-token Tentacle cards");
            foreach (uint id in all) Assert.IsTrue(OcgDuelHost.Supports(id), "Unsupported card " + id);
            using var host = new OcgDuelHost(39700, new[] { main, main.ToArray() }, new[] { extra, extra.ToArray() },
                0, true, true, genders: OcgDuelHost.GenderTable(all, null));
            host.StageNotified += (key, seat, values) => EraEventChecks.AssertDuelNotifyMatchesComPolarity(key,
                values.Length > 0 ? values[0] : 0, values.Length > 4 ? values[4] : 0);
            host.Level[0] = host.Level[1] = OcgBotLevel.Simple;
            for (int step = 0; step < 2500 && !host.Finished; step++) host.Step();
            Assert.IsNull(host.Error, host.Error);
            Assert.IsTrue(host.Finished, "Tentacle mirror duel did not finish");
        });
    }

    [Test]
    public static void TentacleEventDefinitionsAndTriggersAreFaithful()
    {
        var evPath = Path.Combine(Mod, "Events", "Sex", "EraDuel_nsfw", "EraTentacle_Events.json");
        var locPath = Path.Combine(Mod, "Events", "Sex", "EraDuel_nsfw", "EraTentacle_Events_loc.json");
        var list = (JArray)JObject.Parse(File.ReadAllText(evPath))["Events"]["list"];
        var entries = (JObject)JObject.Parse(File.ReadAllText(locPath))["Dictionary"]["Entries"];
        var zh = (JObject)entries["zh-cn"];
        var en = (JObject)entries["en-us"];

        Assert.AreEqual(34, list.Count, "Expected 34 Tentacle events (33 rewritten + 59701_swarm_endPhase)");
        CollectionAssert.AreEquivalent(zh.Properties().Select(p => p.Name), en.Properties().Select(p => p.Name),
            "zh-cn and en-us keys must match");

        var approvedStubs = new HashSet<string>
        {
            "com_eraduel_tentacle_seedbed",
            "com_eraduel_tentacle_spray",
            "com_eraduel_vore_sacrifice"
        };
        var foundStubs = new HashSet<string>();
        var usedKeys = new HashSet<string>();
        var kana = new System.Text.RegularExpressions.Regex(@"[\u3040-\u309F\u30A0-\u30FF]");

        foreach (JObject ev in list)
        {
            string id = (string)ev["ID"];
            Assert.IsFalse(string.IsNullOrWhiteSpace((string)ev["_comment"]), id + " missing _comment");
            Assert.IsFalse(string.IsNullOrWhiteSpace((string)ev["_comment_eraocg"]), id + " missing _comment_eraocg");
            foreach (JObject node in (JArray)ev["events"])
            {
                string line = (string)node["line"];
                if (!string.IsNullOrEmpty(line))
                {
                    usedKeys.Add(line);
                    Assert.IsNotNull(zh[line], id + " missing zh-cn key " + line);
                    Assert.IsNotNull(en[line], id + " missing en-us key " + line);
                }
                if (node["options"] is not JArray opts) continue;
                for (int i = 0; i < opts.Count; i++)
                {
                    var opt = (JObject)opts[i];
                    if (opt["Results"] is JArray res)
                        foreach (JObject r in res)
                            Assert.AreNotEqual("ExecuteAPOnSingleChara", (string)r["Type"], id + " still uses legacy ExecuteAPOnSingleChara");
                    if (opt["apPreviews"] is not JArray aps) continue;
                    int segs = (opt["apSegmentLines"] as JArray)?.Count ?? 0;
                    foreach (JObject ap in aps)
                    {
                        string com = (string)ap["com"];
                        if (com.StartsWith("com_eraduel_", StringComparison.Ordinal))
                        {
                            Assert.IsTrue(approvedStubs.Contains(com), id + " unexpected stub " + com);
                            Assert.AreEqual(0, i, id + " stub " + com + " must be in Option 0");
                            foundStubs.Add(com);
                        }
                        if (com != "com_sex_eraduel_pseudo_birth")
                            Assert.AreEqual(segs * 3, (int)ap["repeat"], id + " repeat mismatch for " + com);
                    }
                }
            }
        }
        CollectionAssert.AreEquivalent(approvedStubs, foundStubs, "Expected exactly the 3 approved stubs");
        CollectionAssert.AreEquivalent(usedKeys, zh.Properties().Select(p => p.Name), "Unused or missing loc keys");
        foreach (var p in zh.Properties())
            Assert.IsFalse(kana.IsMatch((string)p.Value), "Japanese kana in zh-cn key " + p.Name);

        // Verify 39702 both-fields order, 39706 larva_feed host recipient, and 59701 swarm_endPhase emission.
        WithScripts(() =>
        {
            const string script = @"
EraGenderTable={[39704]=1,[59700]=1}
Debug.ReloadFieldBegin(DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
local stork=Debug.AddCard(39702,0,0,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
local ownF=Debug.AddCard(39704,0,0,LOCATION_MZONE,1,POS_FACEUP_ATTACK)
local oppF=Debug.AddCard(59700,1,1,LOCATION_MZONE,0,POS_FACEUP_ATTACK)
local swarm=Debug.AddCard(59701,0,0,LOCATION_MZONE,2,POS_FACEUP_ATTACK)
local szBed=Debug.AddCard(39704,0,0,LOCATION_SZONE,0,POS_FACEUP)
Era.MarkSeedbed(szBed)
Debug.ReloadFieldEnd()
local e1=Effect.CreateEffect(stork)
e1:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
e1:SetCode(EVENT_ADJUST)
e1:SetRange(LOCATION_MZONE)
e1:SetOperation(function(e,tp)
    e:Reset()
    c39702.mark(e,0)
end)
stork:RegisterEffect(e1)
local e2=Effect.CreateEffect(swarm)
e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
e2:SetCode(EVENT_ADJUST)
e2:SetRange(LOCATION_MZONE)
e2:SetOperation(function(e,tp)
    e:Reset()
    c59701.endPhase(e,0)
    Stage.Notify('tentacle_triggers_ok',0)
end)
swarm:RegisterEffect(e2)
aux.BeginPuzzle()";
            const string name = "tentacle_trigger_checks.lua";
            OcgLibrary.SetVirtualScript(name, script);
            var triggers = new List<(string key, int target, int counter)>();
            bool done = false;
            try
            {
                using var duel = OcgDuel.Create(39702);
                Assert.IsTrue(duel.LoadScript(name));
                duel.Start();
                var values = new List<int>();
                for (int i = 0; i < 40 && !done && !duel.Ended; i++)
                {
                    duel.Process();
                    var b = duel.Buffer;
                    for (int o = 0; o < duel.Length;)
                    {
                        int len = OcgMsg.Length(b, o);
                        if (len <= 0) break;
                        if (b[o] == OcgMsg.StageNotify)
                        {
                            string key = OcgStage.ReadNotify(b, o, out _, values);
                            if (key == "tentacle_triggers_ok") done = true;
                            else if (key.StartsWith("duel:", StringComparison.Ordinal))
                                triggers.Add((key, values.Count > 4 ? values[4] : 0, values.Count > 1 ? values[1] : 0));
                        }
                        o += len;
                    }
                }
            }
            finally { OcgLibrary.RemoveVirtualScript(name); }
            Assert.IsTrue(done, "Trigger check script did not finish");
            Assert.IsTrue(triggers.Any(t => t.key == "duel:39702:seedbed_fog" && t.target == 59700 && t.counter == 0),
                "39702 must fire on opponent field first with counter 0");
            Assert.IsTrue(triggers.Any(t => t.key == "duel:39702:seedbed_fog" && t.target == 39704 && t.counter == 3),
                "39702 must fire on own field second with counter 3");
            Assert.IsTrue(triggers.Any(t => t.key == "duel:59701:swarm_endPhase" && t.target == 39704),
                "59701 must fire swarm_endPhase on S&T Seedbed Monster Cards");
        });
    }
}
