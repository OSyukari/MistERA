using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public sealed class OcgMIAChecks
{
    readonly List<string> errors = new List<string>();
    readonly List<(string id, int actor, int recipient, int frame)> events = new List<(string, int, int, int)>();
    static string Root => Directory.GetParent(UnityEngine.Application.dataPath).FullName;
    static string Mod => Path.Combine(Root, "Mods", "OcgScriptsEra");

    [SetUp]
    public void Init()
    {
        errors.Clear();
        events.Clear();
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraMIA.json")));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraGeneric.json")));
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

    OcgBoard Run(string setup, uint activate = 0, bool endPhase = false, bool attack = false)
    {
        const string name = "ocg_mia_setup.lua";
        string lua = @"EraGenderTable={[39761]=1,[14558127]=1,[26077387]=1,[59761]=1}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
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
                                events.Add((id, values[0], values.Count > 4 ? values[4] : 0, values.Count == 6 ? values[5] : 0));
                        }
                        else if (OcgPrompt.IsPrompt(b[off]))
                        {
                            prompt.Parse(b, off);
                            if (prompt.Kind == OcgPromptKind.IdleCommand)
                            {
                                if (activate == 0 && attack)
                                {
                                    duel.Respond(prompt.BattlePhase());
                                    off += len;
                                    continue;
                                }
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
                            else if (prompt.Kind == OcgPromptKind.BattleCommand)
                            {
                                if (attack)
                                {
                                    attack = false;
                                    duel.Respond(prompt.Attack(0));
                                }
                                else
                                {
                                    var board = new OcgBoard();
                                    board.Read(duel, true);
                                    return board;
                                }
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
            case OcgPromptKind.SelectChain: return p.Activatable.Count > 0 ? p.Chain(0) : p.Pass();
            case OcgPromptKind.Option: return p.Choose(0);
            default: throw new AssertionException("Unhandled MIA prompt " + p.Kind);
        }
    }

    [Test]
    public void PowerCellsStackOnlyForOpposingDarkMachines()
    {
        var board = Run(Add(39760, "REMOVED", 1) + Add(39760, "REMOVED", 1)
            + Add(39762, "MZONE") + Add(39762, "MZONE", 1) + Add(14558127, "MZONE", 0, 1));
        Assert.AreEqual(2000, board.Players[0].MZone[0].Attack);
        Assert.AreEqual(1200, board.Players[0].MZone[0].Defense);
        Assert.AreEqual(1800, board.Players[1].MZone[0].Attack);
        Assert.AreEqual(0, board.Players[0].MZone[1].Attack);
    }

    [Test]
    public void OnlyTheStoredPowerCellActorIsNotified()
    {
        Run("local cell=" + Add(39760, "REMOVED", 1) + "Era.SetOrigin(cell,39761,1)\n"
            + Add(39760, "REMOVED", 1) + Add(39764, "DECK", 1), endPhase: true);
        var hit = events.Single(x => x.id == "duel:39760:living_part");
        Assert.AreEqual(39761, hit.actor);
        Assert.AreEqual(39761, hit.recipient);
    }

    [TestCase(39762u)]
    [TestCase(39763u)]
    [TestCase(39764u)]
    public void EndPhaseRecyclesTwoAndDrawsOnlyWithOpponentBanishment(uint code)
    {
        string setup = Add(code, "GRAVE") + Add(39761, "GRAVE") + Add(39764, "DECK") + Add(39764, "DECK", 1);
        var blocked = Run(setup, endPhase: true).Players[0];
        Assert.AreEqual(2, blocked.Grave.Count);
        Assert.IsEmpty(blocked.Hand);
        var active = Run(setup + Add(39760, "REMOVED", 1), endPhase: true).Players[0];
        Assert.IsEmpty(active.Grave);
        Assert.AreEqual(1, active.Hand.Count);
    }

    [Test]
    public void VictimRankUpTransfersTheMonsterAsMaterial()
    {
        var board = Run(Add(39761, "GRAVE") + Add(59760, "MZONE") + Add(39764, "MZONE")
            + Add(59762, "EXTRA"), 39761);
        Assert.IsTrue(board.Players[0].Removed.Any(x => x.Code == 39761));
        var boss = board.Players[0].MZone.Single(x => x?.Code == 59762);
        CollectionAssert.Contains(boss.Overlay, 59760u);
        CollectionAssert.Contains(boss.Overlay, 39764u);
        Assert.AreNotEqual(0u, boss.Status & OcgCardInfo.StatusProcComplete);
    }

    [Test]
    public void VanguardDeploysWithBothFieldsOccupiedAndSearches()
    {
        var board = Run(Add(39762, "HAND") + Add(39761, "MZONE") + Add(39761, "MZONE", 1)
            + Add(39764, "DECK"), 39762);
        Assert.IsTrue(board.Players[0].MZone.Any(x => x?.Code == 39762));
        Assert.IsTrue(board.Players[0].Hand.Any(x => x.Code == 39764));
    }

    [Test]
    public void FollowerSearchesBackRow()
    {
        var board = Run(Add(39763, "HAND") + Add(39762, "MZONE") + Add(99760, "DECK"), 39763);
        Assert.IsTrue(board.Players[0].Hand.Any(x => x.Code == 99760));
    }

    [Test]
    public void LoaderRevivesOnlyGenderlessMachines()
    {
        var board = Run(Add(39764, "MZONE") + Add(39761, "GRAVE") + Add(39762, "GRAVE"), 39764);
        Assert.IsTrue(board.Players[0].MZone.Any(x => x?.Code == 39762));
        Assert.IsTrue(board.Players[0].Grave.Any(x => x.Code == 39761));
    }

    [Test]
    public void PredatorBanishesTheTopThree()
    {
        var board = Run(Add(59760, "MZONE") + Add(39762, "MZONE") + Add(39762, "DECK", 1)
            + Add(39763, "DECK", 1) + Add(39764, "DECK", 1) + Add(39761, "DECK", 1), 59760);
        Assert.IsEmpty(board.Players[0].MZone[0].Overlay);
        Assert.AreEqual(3, board.Players[1].Removed.Count);
        Assert.AreEqual(1, board.Players[1].Deck.Count);
    }

    [Test]
    public void AlienBanishesAllAvailableGraveCardsBelowThree()
    {
        var board = Run(Add(59761, "MZONE") + Add(39762, "MZONE") + Add(39763, "GRAVE", 1)
            + Add(79760, "GRAVE", 1), 59761);
        Assert.IsEmpty(board.Players[0].MZone[0].Overlay);
        Assert.AreEqual(2, board.Players[1].Removed.Count);
        Assert.IsEmpty(board.Players[1].Grave);
    }

    [Test]
    public void TerminatorReturnsToExtraAndDeploysFromDeck()
    {
        var board = Run(Add(59762, "GRAVE") + Add(39762, "DECK") + Add(39764, "DECK", 1), endPhase: true);
        Assert.IsTrue(board.Players[0].Extra.Any(x => x.Code == 59762));
        Assert.IsTrue(board.Players[0].MZone.Any(x => x?.Code == 39762));
    }

    [TestCase(79760u)]
    [TestCase(79761u)]
    public void ProcessingPreservesRayeAndOnlyReplacesFemaleCards(uint code)
    {
        const int raye = 26077387;
        var board = Run(Add(code, "GRAVE") + Add(raye, "REMOVED", 1) + Add(39762, "REMOVED", 1)
            + Add(39762, "MZONE") + Add(39764, "DECK", 1), code, true);
        var cells = board.Players[1].Removed;
        Assert.AreEqual(2, cells.Count);
        Assert.IsTrue(cells.Any(x => x.Code == 39762));
        var cell = cells.Single(x => x.Code == 39760);
        Assert.AreEqual(0u, cell.Level);
        Assert.AreEqual(0, cell.Attack);
        Assert.AreEqual(1900, board.Players[0].MZone[0].Attack);
        Assert.IsTrue(events.Any(x => x.id == $"duel:{code}:torture_process" && x.recipient == raye));
        Assert.IsTrue(events.Any(x => x.id == "duel:39760:living_part" && x.recipient == raye));
    }

    [Test]
    public void AssaultBanishesOnlyMonstersAfterMilling()
    {
        var board = Run(Add(79761, "HAND") + Add(39762, "DECK") + Add(39762, "DECK", 1)
            + Add(39763, "DECK", 1) + Add(79760, "DECK", 1), 79761);
        Assert.AreEqual(2, board.Players[1].Removed.Count);
        Assert.AreEqual(79760u, board.Players[1].Grave.Single().Code);
        Assert.IsTrue(board.Players[0].Grave.Any(x => x.Code == 39762));
    }

    [Test]
    public void FortressReconstructsExtraDeckMonsterInHandWithoutDuplicatingIt()
    {
        var board = Run(Add(99760, "SZONE") + Add(39762, "HAND") + Add(59761, "MZONE", 1), 99760);
        var victim = board.Players[0].Hand.Single();
        Assert.AreEqual(39761u, victim.Code);
        Assert.AreEqual(0, victim.Owner);
        Assert.AreEqual(4u, victim.Level);
        Assert.AreEqual(100, victim.Attack);
        Assert.IsNull(board.Players[1].MZone[0]);
        Assert.IsEmpty(board.Players[1].Removed);
        Assert.IsEmpty(board.Players[1].Extra);
        Assert.IsTrue(events.Any(x => x.id == "duel:99760:torture_process" && x.recipient == 59761));
    }

    [TestCase("MZONE")]
    [TestCase("GRAVE")]
    public void CaptureConvertsOpponentEraTokenBeforeReturningIt(string zone)
    {
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraDogmarra.json")));
        var board = Run("EraGenderTable[179776]=1\n" + Add(99760, "SZONE") + Add(39762, "HAND")
            + Add(179776, zone, 1), 99760);
        Assert.AreEqual(39761u, board.Players[0].Hand.Single().Code);
        Assert.IsNull(board.Players[1].MZone[0]);
        Assert.IsTrue(events.Any(x => x.id == "duel:99760:torture_process" && x.recipient == 179776));
    }

    [Test]
    public void ProcessBanishedEraToken()
    {
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", "EraDogmarra.json")));
        var board = Run("EraGenderTable[179776]=1\n" + Add(79760, "GRAVE") + Add(179776, "REMOVED", 1)
            + Add(39762, "MZONE") + Add(39764, "DECK", 1), 79760, true);
        Assert.AreEqual(39760u, board.Players[1].Removed.Single().Code);
        Assert.IsTrue(events.Any(x => x.id == "duel:79760:torture_process" && x.recipient == 179776));
    }

    [TestCase(59760u)]
    [TestCase(59761u)]
    public void AwakeXyzBattleDrainFramesTwoLinkedCellsAndSkipsUnlinked(uint code)
    {
        const string cells = @"
local function cell(origin)
    local c=Debug.AddCard(39760,1,1,LOCATION_REMOVED,0,POS_FACEUP_ATTACK)
    c:RegisterFlagEffect(ERA_FLAG_ORIGIN_CODE,0,EFFECT_FLAG_CANNOT_DISABLE,1,origin)
end
cell(14558127)
cell(26077387)
";
        Run(Add(code, "MZONE") + Add(39762, "MZONE", 1) + cells + Add(39760, "REMOVED", 1), attack: true);
        var parts = events.Where(x => x.id == $"duel:{code}:living_part").ToArray();
        CollectionAssert.AreEquivalent(new[] { 14558127, 26077387 }, parts.Select(x => x.recipient));
        CollectionAssert.AreEqual(new[] { 2, 1 }, parts.Select(x => x.frame));
    }

    [Test]
    public void RepairFramesMultipleLivingPartsOnce()
    {
        const string cells = @"
local function cell(code)
    local c=Debug.AddCard(39760,1,1,LOCATION_REMOVED,0,POS_FACEUP_ATTACK)
    c:RegisterFlagEffect(ERA_FLAG_ORIGIN_CODE,0,EFFECT_FLAG_CANNOT_DISABLE,1,code)
end
cell(14558127)
cell(26077387)
";
        Run(Add(99761, "GRAVE") + cells + Add(39760, "REMOVED", 1) + Add(39762, "REMOVED"), 99761);
        var parts = events.Where(x => x.id == "duel:99761:living_part").ToArray();
        CollectionAssert.AreEquivalent(new[] { 14558127, 26077387 }, parts.Select(x => x.recipient));
        CollectionAssert.AreEqual(new[] { 2, 1 }, parts.Select(x => x.frame));
    }

    [Test]
    public void SuicideBombRepairsUsingOneOpposingLivingPart()
    {
        var board = Run(Add(99761, "GRAVE") + Add(39760, "REMOVED", 1) + Add(39762, "REMOVED"), 99761);
        Assert.AreEqual(1, board.Players[0].Deck.Count);
        Assert.AreEqual(1, board.Players[0].Removed.Count);
        Assert.IsEmpty(events.Where(x => x.id == "duel:99761:living_part"));
    }

    [Test]
    public void PresetPlaysToCompletion()
    {
        var deck = JObject.Parse(File.ReadAllText(Path.Combine(Mod, "Presets", "Decks", "ERAOCG", "EraMIA.json")));
        uint[] Expand(string zone) => deck[zone].SelectMany(c => Enumerable.Repeat((uint)c["id"], (int)c["copies"])).ToArray();
        var main = Expand("main");
        var extra = Expand("extra");
        EraCatalogChecks.CheckPresetSize(main.Length, extra.Length, "EraMIA");
        CollectionAssert.DoesNotContain(main, 39760u);
        var all = main.Concat(extra).Append(39760u).Distinct().ToArray();
        foreach (uint code in all) Assert.IsTrue(OcgDuelHost.Supports(code), code.ToString());
        using (var host = new OcgDuelHost(99760, new[] { main, main.ToArray() }, new[] { extra, extra.ToArray() },
            0, true, true, genders: OcgDuelHost.GenderTable(all, null)))
        {
            host.Level[0] = host.Level[1] = OcgBotLevel.Simple;
            for (int i = 0; i < 4000 && !host.Finished; i++) host.Step();
            Assert.IsNull(host.Error);
            Assert.IsTrue(host.Finished, "MIA mirror failed to finish within 4000 steps.");
        }
    }
}
