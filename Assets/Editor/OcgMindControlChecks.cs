using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public sealed class OcgMindControlChecks
{
    readonly List<string> errors = new List<string>();
    readonly List<(string id, int actor, int recipient)> events = new List<(string, int, int)>();
    static string Root => Directory.GetParent(UnityEngine.Application.dataPath).FullName;
    static string Mod => Path.Combine(Root, "Mods", "OcgScriptsEra");

    [SetUp]
    public void Init()
    {
        errors.Clear();
        events.Clear();
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraMindControl.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraSlaveTokens.json")));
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

    static string Add(uint id, string zone, int player = 0, int slot = 0)
    {
        string pos = zone == "HAND" || zone == "DECK" || zone == "EXTRA" ? "POS_FACEDOWN" : "POS_FACEUP_ATTACK";
        return $"Debug.AddCard({id},{player},{player},LOCATION_{zone},{slot},{pos})\n";
    }

    OcgBoard Run(string setup, uint activate = 0, bool endPhase = false, int choice = 0)
    {
        const string name = "ocg_mc_setup.lua";
        string lua = @"EraMasterPlayer=0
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
                                events.Add((id, values[0], values.Count > 4 ? values[4] : 0));
                        }
                        else if (OcgPrompt.IsPrompt(b[off]))
                        {
                            prompt.Parse(b, off);
                            if (prompt.Kind == OcgPromptKind.IdleCommand)
                            {
                                if (activate == 0 && endPhase)
                                {
                                    endPhase = false;
                                    duel.Respond(prompt.EndPhase());
                                    off += len;
                                    continue;
                                }
                                if (activate == 0)
                                {
                                    var board = new OcgBoard();
                                    board.Read(duel, true);
                                    return board;
                                }
                                int index = prompt.Activatable.FindIndex(x => x.Card.Code == activate);
                                Assert.GreaterOrEqual(index, 0, "Expected activation of " + activate);
                                duel.Respond(prompt.Activate(index));
                                activate = 0;
                            }
                            else if (activate != 0 && prompt.Kind == OcgPromptKind.SelectChain)
                                duel.Respond(prompt.Pass());
                            else duel.Respond(Answer(prompt, choice));
                        }
                        off += len;
                    }
                }
                throw new AssertionException("Did not reach the expected Main Phase prompt.");
            }
        }
        finally { OcgLibrary.RemoveVirtualScript(name); }
    }

    static OcgReply Answer(OcgPrompt p, int choice)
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
                if (p.Cards.Count == 2 && p.Max >= 2 && p.Cards.All(x => x.Card.Code == 79840 || x.Card.Code == 79841))
                    return p.Select(new[] { 0, 1 });
                return p.Select(Enumerable.Range(0, Math.Max(1, p.Min)).ToArray());
            case OcgPromptKind.SelectTribute:
                return p.Select(Enumerable.Range(0, Math.Max(1, p.Min)).ToArray());
            case OcgPromptKind.EffectYesNo:
            case OcgPromptKind.YesNo: return p.Yes();
            case OcgPromptKind.SelectChain: return p.Activatable.Count > 0 ? p.Chain(0) : p.Pass();
            case OcgPromptKind.Option: return p.Choose(choice);
            default: throw new AssertionException("Unhandled MindControl prompt " + p.Kind);
        }
    }

    static string Deck(int player, int n) => string.Concat(Enumerable.Range(0, n).Select(i => Add(14558127, "DECK", player)));

    [TestCase(79840), TestCase(79841), TestCase(79842), TestCase(79843), TestCase(79844)]
    [TestCase(79845), TestCase(79846), TestCase(79847), TestCase(79848)]
    [TestCase(79853), TestCase(79854), TestCase(79855), TestCase(79857)]
    public void CommandsUseTheDuelistRoleAndShareOnePenalty(int code)
    {
        uint id = (uint)code;
        var player = Run(Add(id, "HAND") + Deck(1, 2), id);
        Assert.AreEqual(7500, player.Players[0].LP);
        Assert.AreEqual(1, player.Players[1].Hand.Count);
        Assert.IsFalse(events.Any(h => h.id == $"duel:{id}:control"));
        var npc = Run("EraMasterPlayer=1\n" + Add(id, "HAND") + Deck(1, 2), id);
        Assert.AreEqual(8000, npc.Players[0].LP);
        Assert.AreEqual(0, npc.Players[1].Hand.Count);
        Assert.AreEqual(1, events.Count(h => h.id == $"duel:{id}:control"));
        var held = Run(Add(id, "HAND") + Add(79840, "HAND") + Add(79850, "HAND") + Deck(1, 3), endPhase: true);
        Assert.AreEqual(7700, held.Players[0].LP);
    }

    [TestCase(0), TestCase(1), TestCase(13)]
    public void ControllerGeneratesExactlyTenThenDrawsToForty(int choice)
    {
        var p = Run(Add(79849, "HAND") + Deck(1, 38), 79849, choice: choice).Players[1];
        Assert.AreEqual(40, p.Deck.Count);
        Assert.AreEqual(8, p.Hand.Count);
        var generated = p.Hand.Concat(p.Deck).Where(c => c.Code != 14558127).ToArray();
        Assert.AreEqual(10, generated.Length);
        if (choice == 0) Assert.IsTrue(generated.All(c => c.Code >= 79840 && c.Code <= 79848));
        else Assert.IsTrue(generated.All(c => c.Code == (choice == 1 ? 79840u : 79857u)));
    }

    [TestCase(39870, 2), TestCase(39871, 4), TestCase(39872, 2)]
    public void ControllerScales(int code, int scale)
    {
        var p = Run(Add((uint)code, "HAND"), (uint)code).Players[0];
        var card = p.SZone.Single(c => c != null && c.Code == code);
        Assert.AreEqual(scale, card.LeftScale);
        Assert.AreEqual(scale, card.RightScale);
    }

    [TestCase(59840, 3, 7), TestCase(59841, 6, 455), TestCase(59842, 1, 2)]
    public void LinksUseTheirAssignedArrows(int code, int rating, int markers)
    {
        var c = Run(Add((uint)code, "MZONE")).Players[0].MZone[0];
        Assert.AreEqual(rating, c.Link);
        Assert.AreEqual(markers, c.LinkMarker);
    }

    [Test]
    public void AdapterBuffsOnlyMC()
    {
        var board = Run(Add(79850, "SZONE", 0, 5) + Add(99734, "MZONE") + Add(14558127, "MZONE", 0, 1)
            + Add(14558127, "HAND", 1) + Add(14558127, "HAND", 1));
        Assert.AreEqual(400, board.Players[0].MZone[0].Attack);
        Assert.AreEqual(2200, board.Players[0].MZone[0].Defense);
        Assert.AreEqual(0, board.Players[0].MZone[1].Attack);
    }

    [Test]
    public void MultitapCreatesDefendingTokenAndCopiesSpellTwice()
    {
        var board = Run(Add(79851, "HAND") + Add(79843, "GRAVE", 1) + Deck(1, 2), 79851);
        var token = board.Players[0].MZone.Single(c => c != null && c.Code == 179851);
        Assert.IsFalse(token.Attacking);
        Assert.AreEqual(100, token.Defense);
        Assert.AreEqual(2, board.Players[1].Hand.Concat(board.Players[1].Deck).Count(c => c.Code == 79843));
        Assert.AreEqual(1, board.Players[1].Hand.Count);
    }

    [Test]
    public void AnnouncementCountsItselfUnderBothSets()
    {
        var p = Run(Add(79852, "HAND"), 79852).Players[1];
        Assert.AreEqual(2, p.Hand.Count);
    }

    [Test]
    public void ServiceBuffScalesWithOpposingMC()
    {
        var p = Run(Add(79856, "GRAVE") + Add(79840, "GRAVE", 1) + Add(99734, "MZONE")).Players[0];
        Assert.AreEqual(100, p.MZone[0].Attack);
        Assert.AreEqual(1900, p.MZone[0].Defense);
    }

    [Test]
    public void LibraryGainsSpellCounter()
    {
        var p = Run(Add(79858, "SZONE") + Add(79840, "HAND") + Add(99734, "MZONE") + Deck(1, 2), 79840).Players[0];
        Assert.AreEqual(100, p.MZone[0].Attack);
        Assert.AreEqual(1, p.SZone[0].Counters.Count);
    }

    [Test]
    public void CandleCreatesOneSpellInOpposingGrave()
    {
        var p = Run(Add(79859, "SZONE") + Deck(1, 3), endPhase: true).Players[1];
        Assert.IsTrue(p.Grave.Any(c => c.Code >= 79840 && c.Code <= 79848));
    }

    [Test]
    public void MassageRequiresTenCounters()
    {
        var state = "Duel.RegisterFlagEffect(1,79859,0,0,1,10)\n";
        Run(state + Add(79885, "HAND"), 79885);
        Assert.IsTrue(events.Any(h => h.id == "duel:79885:massage"));
    }

    [Test]
    public void EnemyControllerCanFlipFromTheHandWithAdapter()
    {
        var p = Run(Add(79850, "SZONE", 0, 5) + Add(99730, "HAND") + Add(99734, "MZONE", 1), 99730).Players[1];
        Assert.IsFalse(p.MZone[0].FaceUp);
        Assert.IsTrue(events.Any(h => h.id == "duel:99730:flip" && h.recipient == 99734));
    }

    [Test]
    public void ApplicationGainsOverlayForOpposingMCSpell()
    {
        var p = Run(Add(99731, "MZONE", 1) + Add(79840, "HAND") + Deck(1, 2), 79840).Players[1];
        Assert.AreEqual(1, p.MZone[0].Overlay.Count);
    }

    [Test]
    public void ReceiverGeneratesTwoAndBothPlayersDraw()
    {
        var board = Run(Add(99734, "HAND") + Deck(0, 2) + Deck(1, 2), 99734);
        Assert.AreEqual(1, board.Players[0].Hand.Count);
        Assert.AreEqual(1, board.Players[1].Hand.Count);
        Assert.AreEqual(3, board.Players[1].Deck.Count);
    }

    [Test]
    public void TransmitterBouncesOneSpell()
    {
        var p = Run(Add(99735, "HAND") + Add(79858, "SZONE"), 99735).Players[0];
        Assert.AreEqual(79858, p.Hand.Single().Code);
        Assert.IsTrue(p.MZone.Any(c => c != null && c.Code == 99735));
    }

    [Test]
    public void SparkPlugCountsDistinctSpells()
    {
        var p = Run(Add(99736, "MZONE") + Add(79840, "GRAVE", 1) + Add(79840, "GRAVE", 1)
            + Add(79841, "GRAVE", 1) + Add(99734, "MZONE", 1)).Players[1];
        Assert.AreEqual(1200, p.MZone[0].Defense);
    }

    [Test]
    public void FanaticPackRecyclesPairsAndAppliesOverflow()
    {
        var p = Run(Add(99737, "PZONE") + Add(79840, "GRAVE", 1) + Add(79841, "GRAVE", 1)
            + Deck(1, 40), 99737).Players[1];
        Assert.IsEmpty(p.Removed, "Erased costs must not be banished.");
        Assert.IsEmpty(p.Grave);
        Assert.AreEqual(1, p.Hand.Count);
        Assert.AreEqual(40, p.Deck.Count);
    }

    [Test]
    public void PresetPlaysToCompletion()
    {
        var deck = JObject.Parse(File.ReadAllText(Path.Combine(Mod, "Presets", "Decks", "ERAOCG", "EraMindControl.json")));
        uint[] Expand(string zone) => deck[zone].SelectMany(c => Enumerable.Repeat((uint)c["id"], (int)c["copies"])).ToArray();
        var main = Expand("main");
        var extra = Expand("extra");
        Assert.AreEqual(40, main.Length);
        Assert.AreEqual(15, extra.Length);
        CollectionAssert.DoesNotContain(main, 179851u);
        var all = main.Concat(extra).Append(179851u).Distinct().ToArray();
        foreach (uint code in all) Assert.IsTrue(OcgDuelHost.Supports(code), code.ToString());
        using (var host = new OcgDuelHost(79849, new[] { main, main.ToArray() }, new[] { extra, extra.ToArray() },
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
            Assert.IsTrue(host.Finished, "MindControl mirror failed to finish within 4000 steps.");
        }
    }
}
