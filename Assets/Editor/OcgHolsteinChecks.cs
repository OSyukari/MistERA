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
        EraCatalogChecks.CheckMainDeck(main.Length, "EraHolstein");
        Assert.LessOrEqual(extra.Length, 15);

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
}
