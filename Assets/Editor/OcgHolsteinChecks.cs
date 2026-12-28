using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public abstract class OcgConvertedCardFixture
{
    readonly List<string> errors = new List<string>();
    protected readonly List<(string id, int actor, int recipient)> events = new List<(string, int, int)>();
    static string Root => Directory.GetParent(UnityEngine.Application.dataPath).FullName;
    protected static string Mod => Path.Combine(Root, "Mods", "OcgScriptsEra");

    [SetUp]
    public void Init()
    {
        errors.Clear();
        events.Clear();
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraHolstein.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraKaikanju.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraSlime.json")));
        OcgLibrary.ScriptError += OnError;
    }

    void OnError(IntPtr duel, string error) => errors.Add(error);

    [TearDown]
    public void CheckErrors()
    {
        OcgLibrary.ScriptError -= OnError;
        Assert.IsEmpty(errors, string.Join("\n", errors));
        foreach (var hit in events)
            EraEventChecks.AssertDuelNotifyMatchesComPolarity(hit.id, hit.actor, hit.recipient);
    }

    protected static string Add(uint id, string zone, int player = 0, int slot = 0)
    {
        string pos = zone == "HAND" || zone == "DECK" || zone == "EXTRA" ? "POS_FACEDOWN" : "POS_FACEUP_ATTACK";
        return $"Debug.AddCard({id},{player},{player},LOCATION_{zone},{slot},{pos})\n";
    }

    protected OcgBoard Run(string setup, uint activate = 0, bool special = false)
    {
        const string name = "ocg_conversion_setup.lua";
        string lua = @"EraMasterPlayer=0
EraGenderTable={[14558127]=1,[39891]=2,[39892]=2,[39893]=2,[39894]=2,[59770]=1,[59771]=1}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
" + setup + "Debug.ReloadFieldEnd()";
        OcgLibrary.SetVirtualScript(name, lua);
        try
        {
            using (var duel = OcgDuel.Create(39761))
            {
                Assert.IsTrue(duel.LoadScript("./script/era.lua"));
                Assert.IsTrue(duel.LoadScript(name));
                duel.Start();
                var prompt = new OcgPrompt();
                var values = new List<int>();
                for (int i = 0; i < 100 && !duel.Ended; ++i)
                {
                    duel.Process();
                    var b = duel.Buffer;
                    for (int off = 0; off < duel.Length;)
                    {
                        int len = OcgMsg.Length(b, off);
                        Assert.Greater(len, 0, "Unexpected message " + b[off]);
                        if (b[off] == OcgMsg.StageNotify)
                        {
                            string id = OcgStage.ReadNotify(b, off, out _, values);
                            if (id.StartsWith("duel:", StringComparison.Ordinal))
                            {
                                int recipient = values.Count > 4 ? values[4] : 0;
                                events.Add((id, values[0], recipient));
                                EraEventChecks.AssertDuelNotifyMatchesComPolarity(id, values[0], recipient);
                            }
                        }
                        else if (OcgPrompt.IsPrompt(b[off]))
                        {
                            prompt.Parse(b, off);
                            if (prompt.Kind == OcgPromptKind.IdleCommand)
                            {
                                if (activate == 0)
                                {
                                    var board = new OcgBoard();
                                    board.Read(duel, true);
                                    return board;
                                }
                                int index = special ? prompt.SpSummonable.FindIndex(x => x.Code == activate) :
                                    prompt.Activatable.FindIndex(x => x.Card.Code == activate);
                                Assert.GreaterOrEqual(index, 0, "Expected activation of " + activate);
                                duel.Respond(special ? prompt.SpSummon(index) : prompt.Activate(index));
                                activate = 0;
                            }
                            else if (activate != 0 && prompt.Kind == OcgPromptKind.SelectChain)
                                duel.Respond(prompt.Pass());
                            else duel.Respond(Answer(prompt));
                        }
                        off += len;
                    }
                }
                throw new AssertionException("Did not reach the expected Main Phase prompt.");
            }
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
            case OcgPromptKind.EffectYesNo:
            case OcgPromptKind.YesNo: return p.Yes();
            case OcgPromptKind.SelectChain: return p.Pass();
            case OcgPromptKind.Option: return p.Choose(0);
            default: throw new AssertionException("Unhandled conversion prompt " + p.Kind);
        }
    }

    protected abstract string Module { get; }

    [Test]
    public void PresetPlaysToCompletion()
    {
        var deck = JObject.Parse(File.ReadAllText(Path.Combine(Mod, "Presets", "Decks", "ERAOCG", "Era" + Module + ".json")));
        uint[] Expand(string zone) => (deck[zone] ?? new JArray()).SelectMany(c => Enumerable.Repeat((uint)c["id"], (int)c["copies"])).ToArray();
        var main = Expand("main");
        var extra = Expand("extra");
        EraCatalogChecks.CheckPresetSize(main.Length, extra.Length, "EraHolstein");

        var all = main.Concat(extra).Distinct().ToArray();
        foreach (uint code in all) Assert.IsTrue(OcgDuelHost.Supports(code), code.ToString());
        using (var host = new OcgDuelHost(79556, new[] { main, main.ToArray() }, new[] { extra, extra.ToArray() },
            0, true, true, genders: OcgDuelHost.GenderTable(all, null)))
        {
            host.StageNotified += (id, seat, values) =>
            {
                if (id.StartsWith("duel:", StringComparison.Ordinal))
                    events.Add((id, values[0], values.Length > 4 ? values[4] : 0));
            };
            host.Level[0] = host.Level[1] = OcgBotLevel.Simple;
            for (int i = 0; i < 4000 && !host.Finished; i++) host.Step();
            Assert.IsNull(host.Error);
            Assert.IsTrue(host.Finished, Module + " mirror failed to finish within 4000 steps.");
        }
    }
}

public sealed class OcgHolsteinChecks : OcgConvertedCardFixture
{
    protected override string Module => "Holstein";
    const uint Source = 14558127;

    [Test]
    public void ConvertsEraTokenAndKeepsItsIdentity()
    {
        string root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(root, "Mods", "OcgScriptsEra", "Cards", "ERAOCG_nsfw", "EraDogmarra.json")));
        var p = Run("EraGenderTable[179776]=1\n" + Add(79556, "HAND") + "local tk=" + Add(179776, "MZONE") + @"
local direct=Effect.CreateEffect(tk)
direct:SetType(EFFECT_TYPE_SINGLE)
direct:SetCode(EFFECT_DIRECT_ATTACK)
Era.RegisterTokenEffect(tk,direct)
assert(tk:IsHasEffect(EFFECT_DIRECT_ATTACK) and not tk:IsStatus(STATUS_INITIALIZING))
local e=Effect.GlobalEffect()
e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
e:SetCode(EVENT_CHAIN_END)
e:SetOperation(function(e)
    e:Reset()
    assert(tk:GetOriginalCode()==179556 and not tk:IsHasEffect(EFFECT_DIRECT_ATTACK))
end)
Duel.RegisterEffect(e,0)
", 79556).Players[0];
        Assert.AreEqual(2, p.MZone.Count(tc => tc != null && tc.Code == 179556 && tc.CurrentCode == 179776));
    }

    [TestCase(79556, 0, 1800), TestCase(79557, 3000, 1200), TestCase(79558, 0, 2400)]
    public void RewritesEveryCopyAndGeneratesExactlyOne(int spell, int attack, int defense)
    {
        uint code = (uint)spell;
        var board = Run(Add(code, "HAND") + Add(Source, "HAND") + Add(Source, "MZONE", 0, 1)
            + Add(Source, "DECK") + Add(Source, "GRAVE") + Add(Source, "GRAVE", 1), code);
        var p = board.Players[0];
        var forms = p.Hand.Concat(p.MZone).Concat(p.Deck).Concat(p.Grave)
            .Where(tc => tc != null && tc.Code == code + 100000).ToArray();
        Assert.AreEqual(5, forms.Length);
        Assert.AreEqual(2, p.MZone.Count(tc => tc != null && tc.Code == code + 100000));
        foreach (var tc in forms.Where(tc => tc.Location != OcgLocation.Deck))
        {
            Assert.AreEqual(Source, tc.CurrentCode, "Lost the stored identity.");
            Assert.AreEqual(Source, tc.ArtOrigin);
            Assert.AreEqual(attack, tc.Attack);
            Assert.AreEqual(defense, tc.Defense);
        }
        Assert.AreEqual(Source, board.Players[1].Grave.Single().Code, "Opponent's copies are unchanged.");
    }

    [Test]
    public void MaximumMovesCopiesAndGeneratedCardIntoExtraDeck()
    {
        var p = Run(Add(79559, "HAND") + Add(Source, "HAND") + Add(Source, "MZONE") + Add(Source, "GRAVE"), 79559).Players[0];
        Assert.AreEqual(4, p.Extra.Count(tc => tc.Code == 179559 && tc.CurrentCode == Source));
    }

    [Test]
    public void FarmConvertsDiscardIntoMatchingSpellSearch()
    {
        var p = Run(Add(79555, "SZONE", 0, 5) + Add(79557, "HAND") + Add(79558, "DECK"), 79555).Players[0];
        Assert.AreEqual(79558, p.Hand.Single().Code);
        Assert.AreEqual(79557, p.Grave.Single().Code);
    }

    [Test]
    public void TrapReturnsFieldCardBeforeAddingHolstein()
    {
        var p = Run(Add(99553, "HAND") + Add(Source, "MZONE") + Add(79556, "DECK"), 99553).Players[0];
        CollectionAssert.AreEquivalent(new[] { Source, 79556u }, p.Hand.Select(tc => tc.Code));
    }

    [Test]
    public void TrapRevivesAndArousesCow()
    {
        var p = Run(Add(99554, "HAND") + Add(179556, "GRAVE"), 99554).Players[0];
        Assert.IsTrue(p.MZone.Any(tc => tc != null && tc.Code == 179556));
        Assert.IsTrue(events.Any(ev => ev.id == "duel:0:arousal_set" && ev.recipient == 179556));
    }

    [Test]
    public void SizeEffectUsesSelectedFemale()
    {
        Run(Add(99555, "HAND") + Add(Source, "MZONE", 1), 99555);
        Assert.IsTrue(events.Any(ev => ev.id == "duel:99555:size" && ev.recipient == Source));
    }

    [Test]
    public void PressureConvertsCapturedMonsterUsingPaidSpell()
    {
        var board = Run(Add(99556, "HAND") + Add(179556, "MZONE") + Add(79556, "DECK") + Add(Source, "MZONE", 1), 99556);
        Assert.IsTrue(board.Players[0].MZone.Any(tc => tc != null && tc.Code == 179556 && tc.CurrentCode == Source));
        Assert.IsTrue(board.Players[0].Grave.Any(tc => tc.Code == 79556));
        Assert.IsTrue(board.Players[1].MZone.All(tc => tc == null));
    }

    [Test]
    public void HolsteinEventsHaveZeroPlaceholdersAndBilingualSourceCoverage()
    {
        var evDoc = JObject.Parse(File.ReadAllText(Path.Combine(Mod, "Events", "Sex", "EraDuel_nsfw", "EraHolstein_Events.json")));
        var locDoc = JObject.Parse(File.ReadAllText(Path.Combine(Mod, "Events", "Sex", "EraDuel_nsfw", "EraHolstein_Events_loc.json")))["Dictionary"]["Entries"];
        var zh = (JObject)locDoc["zh-cn"];
        var en = (JObject)locDoc["en-us"];
        var list = evDoc["Events"]["list"].ToDictionary(e => (string)e["ID"]);

        var expectedIds = new[]
        {
            "EraDuel_99554_drip", "EraDuel_99555_size", "EraDuel_99556_impression",
            "EraDuel_179556_milk", "EraDuel_179556_interrupt",
            "EraDuel_179557_milk", "EraDuel_179557_interrupt",
            "EraDuel_179558_milk", "EraDuel_179558_interrupt",
            "EraDuel_179559_milk", "EraDuel_179559_interrupt"
        };
        CollectionAssert.AreEquivalent(expectedIds, list.Keys);

        var usedKeys = new HashSet<string>();
        foreach (var kv in list)
        {
            var ev = kv.Value;
            Assert.IsNotEmpty((string)ev["_comment"], kv.Key);
            Assert.IsNotEmpty((string)ev["_comment_eraocg"], kv.Key);
            var nodes = ev["events"].ToDictionary(n => (string)n["label"]);
            Assert.IsTrue(nodes.ContainsKey("start"), kv.Key);

            foreach (var node in ev["events"])
            {
                string lineKey = (string)node["line"];
                if (!string.IsNullOrEmpty(lineKey))
                {
                    usedKeys.Add(lineKey);
                    Assert.IsNotEmpty((string)zh[lineKey], $"{kv.Key} missing zh-cn {lineKey}");
                    Assert.IsNotEmpty((string)en[lineKey], $"{kv.Key} missing en-us {lineKey}");
                    Assert.IsFalse(System.Text.RegularExpressions.Regex.IsMatch((string)zh[lineKey], @"[\u3041-\u3096\u30a1-\u30fa]"),
                        $"{kv.Key} kana in zh-cn {lineKey}");
                }
                foreach (var opt in node.SelectTokens("$.options[*]"))
                {
                    foreach (var preview in opt.SelectTokens("$.apPreviews[*]"))
                    {
                        string com = (string)preview["com"];
                        Assert.IsFalse(com.StartsWith("com_eraduel_", StringComparison.Ordinal), $"{kv.Key} still uses placeholder {com}");
                    }
                    foreach (string lbl in new[] { "apSuccessLabel", "apFailureLabel" })
                    {
                        string dst = (string)opt[lbl];
                        if (!string.IsNullOrEmpty(dst)) Assert.IsTrue(nodes.ContainsKey(dst), $"{kv.Key} missing label {dst}");
                    }
                }
            }
        }

        // Verify standardized repeat budgets and COMs per route family
        foreach (int id in new[] { 179556, 179557, 179558, 179559 })
        {
            var milkOpt = list[$"EraDuel_{id}_milk"]["events"].SelectMany(n => n.SelectTokens("$.options[*]")).First(o => o["apPreviews"] != null);
            Assert.AreEqual("com_sex_finger_caress_B", (string)milkOpt["apPreviews"][0]["com"]);
            Assert.AreEqual(12, (int)milkOpt["apPreviews"][0]["repeat"]);
            Assert.AreEqual(4, milkOpt["apSegmentLines"].Count());

            var intOpt = list[$"EraDuel_{id}_interrupt"]["events"].SelectMany(n => n.SelectTokens("$.options[*]")).First(o => o["apPreviews"] != null);
            Assert.AreEqual("com_sex_eraduel_breast_self", (string)intOpt["apPreviews"][0]["com"]);
            Assert.AreEqual(15, (int)intOpt["apPreviews"][0]["repeat"]);
            Assert.AreEqual(5, intOpt["apSegmentLines"].Count());
        }

        // Verify 99555_size branches on duelCounters and scales segments 3/4/5
        var sizeOpts = list["EraDuel_99555_size"]["events"].SelectMany(n => n.SelectTokens("$.options[*]")).Where(o => o["apPreviews"] != null).ToArray();
        Assert.AreEqual(3, sizeOpts.Length);
        CollectionAssert.AreEquivalent(new[] { 9, 12, 15 }, sizeOpts.Select(o => (int)o["apPreviews"][0]["repeat"]).ToArray());
        Assert.IsTrue(sizeOpts.All(o => (string)o["apPreviews"][0]["com"] == "com_sex_eraduel_breast_self"));

        // Verify AP pass (directives 7-9): context tags, silent-AP portraits + FlushAPReport, MilestonesOnly
        var dripPreview = list["EraDuel_99554_drip"]["events"].SelectMany(n => n.SelectTokens("$.options[*].apPreviews[*]")).Single();
        Assert.IsNull(dripPreview["permissions"], "99554_drip forced scene must omit permissions:skip");
        CollectionAssert.Contains(dripPreview["comTags"].Values<string>().ToArray(), "forced");
        CollectionAssert.Contains(dripPreview["doerTags"].Values<string>().ToArray(), "raped");

        var impressionPreview = list["EraDuel_99556_impression"]["events"].SelectMany(n => n.SelectTokens("$.options[*].apPreviews[*]")).Single();
        CollectionAssert.Contains(impressionPreview["receiverTags"].Values<string>().ToArray(), "unconscious");

        foreach (var kv in list)
        {
            var nodes = kv.Value["events"].ToDictionary(n => (string)n["label"]);
            var silentLabels = new HashSet<string>();
            foreach (var node in kv.Value["events"])
            {
                foreach (var opt in node.SelectTokens("$.options[*]").Where(o => o["apPreviews"] != null))
                {
                    Assert.IsTrue((bool?)opt["apSilent"] == true, $"{kv.Key} expected apSilent");
                    Assert.AreEqual("MilestonesOnly", (string)opt["apKojoMode"], $"{kv.Key} expected MilestonesOnly");
                    silentLabels.Add((string)node["label"]);
                }
            }
            var portraitRefs = kv.Value["events"].Select(n => (string)n["UISpec"]?["portraitFromAP"]).Where(s => !string.IsNullOrEmpty(s)).ToHashSet();
            var flushedLabels = kv.Value["events"].SelectMany(n => n.SelectTokens("$.Results[*]"))
                .Where(r => (string)r["Type"] == "FlushAPReport").Select(r => (string)r["arguments"][0]).ToHashSet();
            CollectionAssert.AreEquivalent(silentLabels, portraitRefs, $"{kv.Key} portraitFromAP mismatch");
            CollectionAssert.AreEquivalent(silentLabels, flushedLabels, $"{kv.Key} FlushAPReport mismatch");
        }

        // Verify exact key parity between events and both dictionaries
        CollectionAssert.AreEquivalent(usedKeys, zh.Properties().Select(p => p.Name).ToArray());
        CollectionAssert.AreEquivalent(usedKeys, en.Properties().Select(p => p.Name).ToArray());
    }
}
