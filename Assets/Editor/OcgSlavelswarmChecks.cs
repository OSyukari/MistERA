using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

public abstract class OcgSwarmEyesScenario
{
    protected abstract string Module { get; }
    static string Root => Directory.GetParent(UnityEngine.Application.dataPath).FullName;
    protected static string Mod => Path.Combine(Root, "Mods", "OcgScriptsEra");
    readonly List<string> errors = new List<string>();
    protected readonly List<(string id, int actor, int target, int counters)> events = new List<(string, int, int, int)>();
    protected readonly List<uint> available = new List<uint>();

    [SetUp]
    public void SetUp()
    {
        errors.Clear();
        events.Clear();
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        foreach (string module in new[] { "EraSlavelswarm", "EraIllusionEyes", "EraMindControl", "EraGeneric" })
            OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", module + ".json")));
        OcgLibrary.ScriptError += Error;
    }

    void Error(IntPtr duel, string message) => errors.Add(message);

    [TearDown]
    public void CheckErrors()
    {
        OcgLibrary.ScriptError -= Error;
        Assert.IsEmpty(errors, string.Join("\n", errors));
        foreach (var ev in events)
            EraEventChecks.AssertDuelNotifyMatchesComPolarity(ev.id, ev.actor, ev.target);
    }

    protected static string Add(uint code, string zone, int player = 0, int slot = 0)
    {
        string pos = zone is "HAND" or "DECK" or "EXTRA" ? "POS_FACEDOWN" : "POS_FACEUP_ATTACK";
        return $"Debug.AddCard({code},{player},{player},LOCATION_{zone},{slot},{pos})\n";
    }

    // Positive commands activate, negative commands Special Summon, zero ends the turn.
    protected OcgBoard Play(string setup, params int[] actions)
    {
        const string name = "ocg_swarm_eyes_setup.lua";
        OcgLibrary.SetVirtualScript(name, @"EraGenderTable={[14558127]=1,[39960]=1,[39961]=1,[39962]=1,[39963]=1,[59565]=1,[59566]=1,[59567]=1,[59568]=1,[88001]=1,[88003]=1,[188005]=1,[188009]=1}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
" + setup + "Debug.ReloadFieldEnd()");
        try
        {
            using var duel = OcgDuel.Create(59565);
            Assert.IsTrue(duel.LoadScript(name));
            duel.Start();
            var p = new OcgPrompt();
            var values = new List<int>();
            int next = 0;
            for (int i = 0; i < 500 && !duel.Ended; ++i)
            {
                duel.Process();
                var b = duel.Buffer;
                for (int off = 0; off < duel.Length;)
                {
                    int len = OcgMsg.Length(b, off);
                    Assert.Greater(len, 0, "Unexpected message " + b[off]);
                    if (b[off] == OcgMsg.StageNotify)
                    {
                        var key = OcgStage.ReadNotify(b, off, out _, values);
                        if (key.StartsWith("duel:", StringComparison.Ordinal))
                            events.Add((key, values[0], values.Count > 4 ? values[4] : 0, values[1]));
                    }
                    else if (OcgPrompt.IsPrompt(b[off]))
                    {
                        p.Parse(b, off);
                        if (p.Kind == OcgPromptKind.IdleCommand)
                        {
                            if (next == actions.Length)
                            {
                                available.Clear();
                                available.AddRange(p.Activatable.Select(a => a.Card.Code));
                                var board = new OcgBoard();
                                board.Read(duel, true);
                                return board;
                            }
                            int action = actions[next++];
                            int index = action < 0 ? p.SpSummonable.FindIndex(x => x.Code == -action)
                                : action > 0 ? p.Activatable.FindIndex(x => x.Card.Code == action) : 0;
                            Assert.GreaterOrEqual(index, 0, "Expected command " + action);
                            duel.Respond(action == 0 ? p.EndPhase() : action < 0 ? p.SpSummon(index) : p.Activate(index));
                        }
                        else if (p.Kind == OcgPromptKind.SelectChain)
                        {
                            duel.Respond(p.Pass());
                        }
                        else duel.Respond(Answer(p));
                    }
                    off += len;
                }
            }
            throw new AssertionException("Did not reach the expected Main Phase prompt.");
        }
        finally { OcgLibrary.RemoveVirtualScript(name); }
    }

    static OcgReply Answer(OcgPrompt p)
    {
        switch (p.Kind)
        {
            case OcgPromptKind.SelectPlace:
                var places = new List<OcgPlace>();
                p.AvailablePlaces(places);
                return p.Place(new[] { places.First() });
            case OcgPromptKind.SelectPosition:
                return p.Position(Enumerable.Range(0, 4).Select(i => 1 << i).First(i => (p.Mask & i) != 0));
            case OcgPromptKind.SelectCard:
            case OcgPromptKind.SelectTribute:
                return p.Select(Enumerable.Range(0, Math.Max(1, p.Min)).ToArray());
            case OcgPromptKind.SelectUnselect: return p.Finishable ? p.Finish() : p.Pick(0);
            case OcgPromptKind.EffectYesNo:
            case OcgPromptKind.YesNo: return p.Yes();
            case OcgPromptKind.Option: return p.Choose(0);
            default: throw new AssertionException("Unhandled ERA prompt " + p.Kind);
        }
    }

    [Test]
    public void PresetPlaysToCompletion()
    {
        var deck = JObject.Parse(File.ReadAllText(Path.Combine(Mod, "Presets", "Decks", "ERAOCG", Module + ".json")));
        uint[] Expand(string zone) => deck[zone].SelectMany(c => Enumerable.Repeat((uint)c["id"], (int)c["copies"])).ToArray();
        var main = Expand("main");
        var extra = Expand("extra");
        EraCatalogChecks.CheckMainDeck(main.Length, Module);
        Assert.LessOrEqual(extra.Length, 15);
        var all = main.Concat(extra).Distinct().ToArray();
        foreach (uint code in all) Assert.IsTrue(OcgDuelHost.Supports(code), code.ToString());
        using var host = new OcgDuelHost(59565, new[] { main, main.ToArray() }, new[] { extra, extra.ToArray() },
            0, true, true, genders: OcgDuelHost.GenderTable(all, null));
        host.Level[0] = host.Level[1] = OcgBotLevel.Simple;
        for (int i = 0; i < 4000 && !host.Finished; i++) host.Step();
        Assert.IsNull(host.Error);
        Assert.IsTrue(host.Finished, Module + " mirror failed to finish within 4000 steps.");
    }
}


public sealed class OcgSlavelswarmChecks : OcgSwarmEyesScenario
{
    protected override string Module => "EraSlavelswarm";

    [Test]
    public void CharacterKeywordsReachTheCoreAcrossAllThreeCatalogs()
    {
        string mods = Directory.GetParent(Mod).FullName;
        foreach (var path in new[] {
            Path.Combine(mods, "OcgScripts", "Cards", "OCG", "Shaddoll.json"),
            Path.Combine(Mod, "Cards", "ERAOCG_original", "EraOriginalShaddoll.json"),
            Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraShadDOLL.json"),
            Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraLiveWin.json"),
            Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraHolstein.json") })
            OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(path));

        string Match(uint id, string zone, string key) =>
            "local c=" + Add(id, zone) + $"assert(c:IsSetCard({key}),'{id} missing {key}')\n";
        Play(Match(39960, "DECK", "SET_WINDA") + Match(59565, "EXTRA", "SET_WINDA")
            + Match(11830, "DECK", "SET_WINDA") + Match(32467459, "EXTRA", "SET_WINDA")
            + Match(94977269, "EXTRA", "SET_WINDA") + "assert(c:IsSetCard(SET_SHADDOLL))\n"
            + Match(39962, "DECK", "SET_ARIEL") + Match(59567, "EXTRA", "SET_ARIEL")
            + "assert(c:IsType(TYPE_RITUAL) and c:IsSetCard(SET_LSWARM))\n"
            + Match(50907446, "EXTRA", "SET_ARIEL") + Match(97518132, "DECK", "SET_ARIEL")
            + Match(39963, "DECK", "SET_EMILIA") + Match(59568, "EXTRA", "SET_EMILIA")
            + Match(79555, "DECK", "SET_HORUS") + Match(179556, "DECK", "SET_HORUS")
            + Match(99674, "DECK", "SET_LIVE_TWIN") + "assert(not c:IsSetCard(SET_EVIL_TWIN))\n"
            + Match(59530, "EXTRA", "SET_SHADDOLL") + "assert(not c:IsSetCard(SET_WINDA))\n");
    }

    [TestCase(39960, 59565, 6)]
    [TestCase(39961, 59566, 8)]
    public void GraveTunerGainsLevelsAndBanishesItselfForDifferenceSummon(int tuner, int boss, int level)
    {
        var setup = Add((uint)tuner, "GRAVE") + Add(39962, "MZONE") + Add((uint)boss, "EXTRA");
        var side = Play(setup, tuner).Players[0];
        Assert.AreEqual((uint)level, side.MZone.Single(c => c?.Code == tuner).Level);
        side = Play(setup, tuner, tuner).Players[0];
        Assert.IsTrue(side.MZone.Any(c => c?.Code == boss));
        Assert.IsTrue(side.Removed.Any(c => c.Code == tuner));
        AssertSingleTransformation(tuner);
    }

    [TestCase(39962, 59567)]
    [TestCase(39963, 59568)]
    public void RitualRequiresSeparateMaterialAfterPayingTheCost(int starter, int boss)
    {
        var setup = Add((uint)starter, "MZONE") + Add((uint)boss, "EXTRA");
        Play(setup);
        CollectionAssert.DoesNotContain(available, (uint)starter);
        var side = Play(setup + Add(39961, "HAND"), starter).Players[0];
        Assert.IsTrue(side.MZone.Any(c => c?.Code == boss));
        AssertSingleTransformation(starter);
        if (starter == 39963) Assert.IsTrue(side.Hand.Any(c => c.Code == 128162));
    }

    void AssertSingleTransformation(int starter)
    {
        var notification = events.Single(ev => ev.id == $"duel:{starter}:transform");
        Assert.AreEqual(starter, notification.actor);
        Assert.AreEqual(starter, notification.target);
    }

    [TestCase(39960, 59565)]
    [TestCase(39961, 59566)]
    [TestCase(39962, 59567)]
    [TestCase(39963, 59568)]
    public void NegatedSummonPaysCostWithoutTransformation(int starter, int boss)
    {
        bool tuner = starter == 39960 || starter == 39961;
        string setup = tuner
            ? Add((uint)starter, "GRAVE") + Add(39962, "MZONE")
            : Add((uint)starter, "MZONE") + Add(39961, "HAND");
        setup += Add((uint)boss, "EXTRA") + "local blocker=" + Add(89631139, "MZONE", 1) + $@"
local stop=Effect.CreateEffect(blocker)
stop:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
stop:SetRange(LOCATION_MZONE)
stop:SetCode(EVENT_CHAIN_SOLVING)
stop:SetOperation(function(e,tp,eg,ep,ev,re)
    if re:GetHandler():IsCode({starter}) and Duel.GetChainInfo(ev,CHAININFO_TRIGGERING_LOCATION)==LOCATION_MZONE then
        Duel.NegateEffect(ev)
    end
end)
blocker:RegisterEffect(stop)
";
        var side = Play(setup, tuner ? new[] { starter, starter } : new[] { starter }).Players[0];
        // Denebola's separate leave-field effect recovers itself after the negated chain.
        var destination = tuner ? side.Removed : starter == 39962 ? side.Hand : side.Grave;
        Assert.IsTrue(destination.Any(c => c.Code == starter));
        Assert.IsTrue(side.Extra.Any(c => c.Code == boss));
        Assert.IsFalse(events.Any(ev => ev.id == $"duel:{starter}:transform" || ev.id == $"duel:{starter}:transform_other"));
    }

    [Test]
    public void RemnantOnlyGainsLevelsBesideAnEligibleXyz()
    {
        var setup = Add(128162, "MZONE");
        Assert.AreEqual(1u, Play(setup).Players[0].MZone[0].Level);
        Assert.AreEqual(4u, Play(setup + Add(91279700, "MZONE", 0, 1)).Players[0].MZone[0].Level);
    }

    [Test]
    public void RemnantVanishesWhenDestroyedWithoutEnteringTheDeck()
    {
        var side = Play(Add(128162, "MZONE") + Add(88002, "MZONE", 0, 1) + Add(39962, "MZONE", 1), 88002).Players[0];
        Assert.IsTrue(side.MZone.All(c => c == null));
        Assert.IsTrue(side.SZone.Any(c => c?.Code == 88002));
        Assert.AreEqual(0, side.DeckCount + side.ExtraCount + side.GraveCount + side.HandCount + side.RemovedCount);
    }

    [Test]
    public void MorriganHalvesAttackAndRecoversHalfOriginalAttack()
    {
        var board = Play(Add(59565, "MZONE") + Add(39960, "GRAVE") + Add(39962, "MZONE", 1), 59565);
        Assert.AreEqual(525, board.Players[1].MZone[0].Attack);
        Assert.AreEqual(8525, board.Players[0].LP);
        Assert.IsTrue(events.Any(e => e.id == "duel:59565:capture" && e.target == 39962));
    }

    [Test]
    public void PoleiaNeedsAnotherCaptiveToLockFemaleGraveEffects()
    {
        var setup = Add(59566, "MZONE", 1) + Add(39961, "GRAVE") + Add(39962, "MZONE");
        Play(setup);
        CollectionAssert.Contains(available, 39961u);
        Play(setup + Add(59565, "MZONE", 1, 1));
        CollectionAssert.DoesNotContain(available, 39961u);
    }

    [TestCase(59567, 3075)]
    [TestCase(59568, 3050)]
    public void RitualBossCapturesAnOpposingFemaleAndGainsAttack(int code, int attack)
    {
        var board = Play(Add((uint)code, "MZONE") + Add(39962, "GRAVE", 1), code);
        var side = board.Players[0];
        Assert.AreEqual(attack, side.MZone[0].Attack);
        Assert.IsTrue((code == 59567 ? side.MZone : side.SZone).Any(c => c?.Code == 39962 && c.Owner == 1));
        Assert.IsTrue(events.Any(ev => ev.id == $"duel:{code}:capture" && ev.target == 39962));
    }

    [Test]
    public void InfestationSearchesOneMonsterAndRaisesTheChosenSlavesLevel()
    {
        var side = Play(Add(79816, "HAND") + Add(39960, "MZONE") + Add(39963, "DECK"), 79816, 79816).Players[0];
        Assert.IsTrue(side.Hand.Any(c => c.Code == 39963));
        Assert.AreEqual(6u, side.MZone[0].Level);
    }

    [TestCase(39960, 59565)]
    [TestCase(39961, 59566)]
    [TestCase(39962, 59567)]
    [TestCase(39963, 59568)]
    public void OppositeSeatTransformEmitsTransformOther(int starter, int boss)
    {
        bool tuner = starter == 39960 || starter == 39961;
        string setup = "EraMasterPlayer=1\n" + (tuner
            ? Add((uint)starter, "GRAVE") + Add(39962, "MZONE")
            : Add((uint)starter, "MZONE") + Add(39961, "HAND"))
            + Add((uint)boss, "EXTRA");
        Play(setup, tuner ? new[] { starter, starter } : new[] { starter });
        Assert.IsFalse(events.Any(ev => ev.id == $"duel:{starter}:transform"));
        var notification = events.Single(ev => ev.id == $"duel:{starter}:transform_other");
        Assert.AreEqual(starter, notification.actor);
        Assert.AreEqual(starter, notification.target);
    }

    [Test]
    public void SlavelswarmNarrationLocalesCommentsAndSharedReporting()
    {
        string eventsDir = Path.Combine(Mod, "Events", "Sex", "EraDuel_nsfw");
        var list = (JArray)JObject.Parse(File.ReadAllText(Path.Combine(eventsDir, "EraSlavelswarm_Events.json")))["Events"]["list"];
        var loc = JObject.Parse(File.ReadAllText(Path.Combine(eventsDir, "EraSlavelswarm_Events_loc.json")))["Dictionary"]["Entries"];
        var en = (JObject)loc["en-us"];
        var zh = (JObject)loc["zh-cn"];

        Assert.AreEqual(12, list.Count);
        CollectionAssert.AreEquivalent(en.Properties().Select(p => p.Name), zh.Properties().Select(p => p.Name));
        var kana = new Regex(@"[\u3040-\u309F\u30A0-\u30FF]");
        var placeholder = new Regex(@"\$[A-Za-z0-9_.]+\$");
        foreach (var prop in zh.Properties())
        {
            string zhText = (string)prop.Value;
            string enText = (string)en[prop.Name];
            Assert.IsFalse(string.IsNullOrWhiteSpace(zhText), prop.Name);
            Assert.IsFalse(string.IsNullOrWhiteSpace(enText), prop.Name);
            Assert.IsFalse(kana.IsMatch(zhText), $"{prop.Name} contains Japanese kana.");
            var zhVars = placeholder.Matches(zhText).Cast<Match>().Select(m => m.Value).OrderBy(v => v).ToArray();
            var enVars = placeholder.Matches(enText).Cast<Match>().Select(m => m.Value).OrderBy(v => v).ToArray();
            CollectionAssert.AreEqual(enVars, zhVars, $"Placeholder mismatch on {prop.Name}.");
        }

        const BindingFlags inst = BindingFlags.Instance | BindingFlags.NonPublic;
        var logOnce = typeof(global::Event.EventEntry.Options).GetMethod("LogOnce", inst);
        var kojoMode = typeof(global::Event.EventEntry.Options).GetMethod("KojoMode", inst);
        var usedKeys = new HashSet<string>();

        foreach (var ev in list)
        {
            string id = (string)ev["ID"];
            string comment = (string)ev["_comment"];
            Assert.IsFalse(string.IsNullOrWhiteSpace(comment), $"{id} missing _comment.");
            Assert.IsTrue(comment.Contains(".ERB"), $"{id} _comment should cite its JP ERB source.");

            foreach (var lineToken in ev.SelectTokens("$.events[*].line"))
            {
                string key = (string)lineToken;
                if (string.IsNullOrEmpty(key)) continue;
                usedKeys.Add(key);
                Assert.IsNotNull(en[key], $"{id} missing en-us key {key}");
                Assert.IsNotNull(zh[key], $"{id} missing zh-cn key {key}");
            }

            foreach (var optToken in ev.SelectTokens("$.events[*].options[*]").Where(o => o["apPreviews"] != null))
            {
                var opt = optToken.ToObject<global::Event.EventEntry.Options>();
                Assert.IsTrue((bool)logOnce.Invoke(opt, new object[] { EventTrigger.OnDuelEffect }), $"{id} must inherit block logging.");
                Assert.AreEqual(APKojoMode.SuccessOnly, kojoMode.Invoke(opt, new object[] { EventTrigger.OnDuelEffect }), $"{id} must inherit SuccessOnly kojo.");
            }

            if (id.Contains("_transform"))
            {
                bool other = id.EndsWith("_other", StringComparison.Ordinal);
                string card = id.Split('_')[1];
                var validators = (JArray)ev["TargetValidators"];
                Assert.AreEqual(other ? "duelOpponent" : "duelOwner", (string)validators[1]["extraScopeArguments"][0], id);
                var entries = ev["events"].ToDictionary(n => (string)n["label"]);
                string expectedCom = card == "39960" || card == "39961" ? "com_sex_P_cowgirl_A" : "com_sex_P_cowgirl";
                var apOpt = entries["start"]["options"][0];
                Assert.IsTrue((bool?)apOpt["apSilent"] == true, id);
                Assert.AreEqual(expectedCom, (string)apOpt["apPreviews"][0]["com"], id);
                Assert.AreEqual("desc", (string)apOpt["apSuccessLabel"], id);
                Assert.AreEqual("desc_fail", (string)apOpt["apFailureLabel"], id);
                Assert.AreEqual($"ed_{card}_transform_0", (string)entries["desc"]["line"], id);
                Assert.AreEqual("start", (string)entries["desc"]["UISpec"]?["portraitFromAP"], id);
                Assert.IsTrue(entries["desc"]["Results"].Any(r => (string)r["Type"] == "FlushAPReport" && (string)r["arguments"][0] == "start"), id);
                Assert.AreEqual("completed", (string)entries["desc"]["nextEntryLabel"], id);
                Assert.AreEqual($"ed_{card}_transform_0", (string)entries["desc_fail"]["line"], id);
                Assert.AreEqual("finish", (string)entries["desc_fail"]["nextEntryLabel"], id);
                Assert.IsTrue(entries["finish"]["Results"].Any(r => (string)r["Type"] == "FlushAPReport" && (string)r["arguments"][0] == "start"), id);
                Assert.AreEqual($"ed_{card}_transform_end", (string)entries["completed"]["line"], id);
            }
            else
            {
                string card = id.Split('_')[1];
                var entries = ev["events"].ToDictionary(n => (string)n["label"]);
                Assert.IsTrue((bool?)entries["ap_capture"]["options"][0]["apSilent"] == true, id);
                Assert.AreEqual($"ed_{card}_capture_0", (string)entries["opening"]["line"], id);
                Assert.AreEqual("ap_capture", (string)entries["opening"]["UISpec"]?["portraitFromAP"], id);
                Assert.IsTrue(entries["opening"]["Results"].Any(r => (string)r["Type"] == "FlushAPReport" && (string)r["arguments"][0] == "ap_capture"), id);
                Assert.AreEqual($"ed_{card}_capture_end", (string)entries["completed"]["line"], id);
                Assert.AreEqual("ed_swarm_mist_end", (string)entries["mist_end"]["line"], id);
                if (card == "59565")
                {
                    var preview = entries["ap_capture"]["options"][0]["apPreviews"][0].ToObject<EventAPPreview>();
                    Assert.AreEqual("com_sex_oral_kiss_tongue", preview.com);
                    Assert.IsTrue(preview.ignoreRequireExisting);
                    Assert.IsFalse(preview.allowUpgrade);
                }
                if (card == "59567")
                {
                    var opts = (JArray)entries["ap_capture"]["options"];
                    Assert.AreEqual("com_eraduel_vore_sacrifice", (string)opts[0]["apPreviews"][0]["com"]);
                    Assert.AreEqual("com_sex_eraduel_restraint_expose", (string)opts[1]["apPreviews"][0]["com"]);
                }
            }
        }

        CollectionAssert.AreEquivalent(en.Properties().Select(p => p.Name), usedKeys, "Unused Slavelswarm localization keys found.");
    }

    [Test]
    public void SlavelswarmEligibilityCoversBothSeatsAnatomyExactKissAndStages()
    {
        var prior = scr_System_CentralControl.current;
        var priorSerializer = scr_System_Serializer.current;
        var host = new GameObject("Slavelswarm eligibility");
        host.SetActive(false);
        var source = ScriptableObject.CreateInstance<Character_Trainable>();
        var target = ScriptableObject.CreateInstance<Character_Trainable>();
        var owner = ScriptableObject.CreateInstance<Character_Trainable>();
        var opponent = ScriptableObject.CreateInstance<Character_Trainable>();
        try
        {
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            scr_System_CentralControl.current = host.AddComponent<scr_System_CentralControl>();
            scr_System_CentralControl.current._SafeMode = true;
            var serializer = scr_System_Serializer.current = host.AddComponent<scr_System_Serializer>();
            typeof(scr_System_Serializer).GetField("sensitivityClass_statusID_LookUp", fields)
                .SetValue(serializer, new Dictionary<string, string> { ["B"] = "test_b" });

            var tags = typeof(Character_Body).GetField("_bodyTagCache", fields);
            var internals = typeof(Character_Body).GetField("internals", fields);
            var organ = new BodyInternal_Instance();
            typeof(BodyInternal_Instance).GetField("basePointer", fields)
                .SetValue(organ, new BodyInternal_Base { sensitivityClassString = "B" });

            source.Body = new Character_Body();
            target.Body = new Character_Body();
            owner.Body = new Character_Body();
            opponent.Body = new Character_Body();
            internals.SetValue(target.Body, new List<BodyInternal_Instance> { organ });

            var scopes = new Dictionary<string, List<Character_Trainable>>
            {
                ["duelSource"] = new List<Character_Trainable> { source },
                ["duelTargets"] = new List<Character_Trainable> { target },
                ["duelOwner"] = new List<Character_Trainable> { owner },
                ["duelOpponent"] = new List<Character_Trainable> { opponent },
                ["duelMaster"] = new List<Character_Trainable> { owner }
            };
            var resolve = typeof(EraDuelEvents).GetMethod("ResolveEligibility", BindingFlags.NonPublic | BindingFlags.Static);
            (bool ok, string stages) Check(int card, string trigger)
            {
                var args = new object[] { card, trigger, scopes, null, null };
                bool ok = (bool)resolve.Invoke(null, args);
                return (ok, (string)args[4]);
            }

            // 39960-39963: seat 0 (transform -> duelOwner) vs seat 1 (transform_other -> duelOpponent)
            target.isTemporaryActor = false;
            owner.isTemporaryActor = opponent.isTemporaryActor = false;
            tags.SetValue(owner.Body, new Dictionary<string, bool> { ["penis"] = true });
            tags.SetValue(opponent.Body, new Dictionary<string, bool> { ["penis"] = false });
            tags.SetValue(target.Body, new Dictionary<string, bool> { ["anus"] = true, ["vagina"] = false });
            Assert.IsTrue(Check(39960, "transform").ok);
            Assert.IsFalse(Check(39960, "transform_other").ok, "Opponent has no penis.");
            Assert.IsFalse(Check(39962, "transform").ok, "Target has no vagina.");

            tags.SetValue(opponent.Body, new Dictionary<string, bool> { ["penis"] = true });
            tags.SetValue(target.Body, new Dictionary<string, bool> { ["anus"] = false, ["vagina"] = true });
            Assert.IsFalse(Check(39961, "transform_other").ok, "Target has no anus.");
            Assert.IsTrue(Check(39963, "transform_other").ok);

            // 59565 exact kiss requires both mouths; 59567 requires duelMaster
            source.isTemporaryActor = false;
            tags.SetValue(source.Body, new Dictionary<string, bool> { ["mouth"] = true });
            tags.SetValue(target.Body, new Dictionary<string, bool> { ["mouth"] = false });
            Assert.AreEqual((true, "mist"), Check(59565, "capture"), "Missing target mouth falls back to mist only.");
            tags.SetValue(target.Body, new Dictionary<string, bool> { ["mouth"] = true });
            Assert.AreEqual((true, "both"), Check(59565, "capture"));

            scopes["duelMaster"] = new List<Character_Trainable>();
            Assert.AreEqual((true, "mist"), Check(59567, "capture"), "Missing duelMaster disables pair stage.");
            scopes["duelMaster"] = new List<Character_Trainable> { opponent };
            Assert.AreEqual((true, "both"), Check(59567, "capture"), "Opposite-seat master still qualifies 59567.");
        }
        finally
        {
            scr_System_Serializer.current = priorSerializer;
            scr_System_CentralControl.current = prior;
            UnityEngine.Object.DestroyImmediate(host);
            UnityEngine.Object.DestroyImmediate(source);
            UnityEngine.Object.DestroyImmediate(target);
            UnityEngine.Object.DestroyImmediate(owner);
            UnityEngine.Object.DestroyImmediate(opponent);
        }
    }
}
