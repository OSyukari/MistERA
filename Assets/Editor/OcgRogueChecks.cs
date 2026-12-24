using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public sealed class OcgRogueChecks
{
    static string Root => Directory.GetParent(UnityEngine.Application.dataPath).FullName;
    static string Mod => Path.Combine(Root, "Mods", "OcgScriptsEra");
    readonly List<string> errors = new List<string>();
    readonly List<(string id, int actor, int target, int counters)> events = new List<(string, int, int, int)>();
    readonly List<uint> available = new List<uint>();

    [SetUp]
    public void SetUp()
    {
        errors.Clear();
        events.Clear();
        OcgLibrary.InitializeDefault(Path.Combine(Root, "Data"));
        foreach (string module in new[] { "EraRogue", "EraASkyStriker", "EraCrysisters" })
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

    static string Add(uint code, string zone, int player = 0, int slot = 0)
    {
        string pos = zone is "HAND" or "DECK" or "EXTRA" ? "POS_FACEDOWN" : "POS_FACEUP_ATTACK";
        return $"Debug.AddCard({code},{player},{player},LOCATION_{zone},{slot},{pos})\n";
    }

    static string Bound(int slot) => "local host=" + Add(14558127, "SZONE", 0, slot)
        + "host:RegisterFlagEffect(59865,0,EFFECT_FLAG_SET_AVAILABLE,1)\n";

    // The arrival trigger is queued before chain end and checked after it.
    static string FemaleWithGraveTrigger() => "local female=" + Add(14558127, "DECK") + @"
local arrival=Effect.CreateEffect(female)
arrival:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_F)
arrival:SetProperty(EFFECT_FLAG_DELAY)
arrival:SetCode(EVENT_TO_GRAVE)
arrival:SetOperation(function(e,tp) Duel.Damage(tp,555,REASON_EFFECT) end)
female:RegisterEffect(arrival)
";

    // Positive commands activate, negative commands Special Summon, zero ends the turn.
    OcgBoard Play(string setup, params int[] actions)
    {
        const string name = "ocg_rogue_setup.lua";
        OcgLibrary.SetVirtualScript(name, @"EraGenderTable={[14558127]=1,[39713]=1,[39714]=1}
Debug.ReloadFieldBegin(DUEL_ATTACK_FIRST_TURN+DUEL_SIMPLE_AI,5)
Debug.SetPlayerInfo(0,8000,0,0)
Debug.SetPlayerInfo(1,8000,0,0)
" + setup + "Debug.ReloadFieldEnd()");
        try
        {
            using var duel = OcgDuel.Create(59865);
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
                            int index = p.Activatable.FindIndex(a => a.Card.Code == 39896);
                            duel.Respond(index >= 0 ? p.Chain(index) : p.Pass());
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
            default: throw new AssertionException("Unhandled Rogue prompt " + p.Kind);
        }
    }

    static string Opening(uint unit) => Add(39895, "HAND") + Add(39896, "HAND") + Add(59865, "EXTRA")
        + Add(unit, "EXTRA") + Add(14558127, "DECK") + Add(79875, "DECK");

    [Test]
    public void BoundArtworkUsesSourceKeysAndFormFallbacks()
    {
        var method = typeof(MistEra.Duels.DuelCatalog).Assembly.GetType("MistEra.Duels.DuelArtwork")
            .GetMethod("FindCharacterVariant", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        var files = new Dictionary<string, string> {
            ["59866_char_1815"] = "shared", ["79556_char_1260"] = "common",
            ["79557_char_1260"] = "small", ["79557_char_1261"] = "specific",
            ["59725_char_1881"] = "pinzhen", ["79720_char_1260"] = "ecm"
        };
        var host = new CardsDB.CardInfo();
        var stored = new CardsDB.CardInfo();
        string Resolve(int group, int source, int artOverride = 0)
        {
            host.eraVariantArtHost = group;
            stored.eraArtCharacterId = source;
            return (string)method.Invoke(null, new object[] { host, stored, artOverride, files });
        }
        host.id = 59867;
        Assert.AreEqual("erachar:59866:1815", Resolve(59866, 1815));
        Assert.IsNull(Resolve(59866, 1816));
        Assert.AreEqual("erachar:59725:1881", Resolve(59725, 1881));
        Assert.AreEqual("erachar:79557:1260", Resolve(79557, 1260));
        Assert.AreEqual("erachar:79556:1260", Resolve(79557, 1260, 79556));
        Assert.AreEqual("erachar:79556:1260", Resolve(79559, 1260));
        Assert.AreEqual("erachar:79720:1260", Resolve(0, 1260, 79720));
        stored.eraocgId = 1261;
        Assert.AreEqual("erachar:79557:1261", Resolve(79557, 1260));

        files["59866_char_1320"] = "primary";
        files["59866_char_1335"] = "secondary";
        files["59867_char_2810"] = "unit";
        stored.eraocgId = 41335;
        stored.eraSourceLinks = new[] { 1320, 1335 };
        Assert.AreEqual("erachar:59866:1320", Resolve(59866, 0));
        files.Remove("59866_char_1320");
        Assert.AreEqual("erachar:59866:1335", Resolve(59866, 0));
        stored.eraLinks = new[] { 1881 };
        Assert.IsNull(Resolve(59866, 0), "An unrelated primary must not donate a secondary illustration.");
        stored.eraCharacter = "era_duel_2810";
        Assert.AreEqual("erachar:59867:2810", Resolve(59866, 0));
        Assert.AreEqual("erachar:59866:1815", Resolve(59866, 1815));
    }

    [Test]
    public void DracoOverlaysAndGrendiosLinksTheExactHost()
    {
        var side = Play(Opening(59866), 39895, -59865, 59865).Players[0];
        CollectionAssert.Contains(side.MZone.Single(c => c?.Code == 59865).Overlay, 39895u);
        var unit = side.MZone.Single(c => c?.Code == 59866);
        Assert.AreNotEqual(0u, unit.Type & 0x08000000u);
        Assert.AreEqual(8u, unit.Level);
        Assert.AreEqual(59866u, unit.CurrentCode, "Binding must preserve the rules name");
        Assert.AreEqual(14558127u, unit.ArtOrigin, "Artwork follows the bound card");
        Assert.AreEqual(14558127u, side.SZone.Single(c => c != null).Code);
        Assert.IsTrue(events.Any(e => e.id == "duel:59865:converted" && e.target == 14558127));
    }

    [TestCase(59866)]
    [TestCase(59867)]
    [TestCase(59868)]
    public void GrendiosSummonsHyperdimensionIntoMainZoneWithBothExtraZonesOccupied(int unit)
    {
        // Slot 5 on each side occupies opposite physical Extra Monster Zones. Neither card supplies Link arrows.
        var setup = Add(59865, "MZONE", 0, 5) + Add(59865, "MZONE", 1, 5)
            + Add(39896, "HAND") + Add(14558127, "DECK") + Add((uint)unit, "EXTRA");
        var board = Play(setup, 59865);
        foreach (var side in board.Players)
            Assert.AreEqual(59865u, side.MZone[5]?.Code);
        var player = board.Players[0];
        Assert.IsTrue(player.MZone.Take(5).Any(c => c?.Code == (uint)unit));
        Assert.IsEmpty(player.Extra);
        Assert.AreEqual(14558127u, player.SZone.Single(c => c != null).Code);
    }

    [Test]
    public void XyzMaterialsCanTriggerFromUnderGrendios()
    {
        var draco = Play(Add(39895, "MZONE") + Add(59865, "EXTRA")
            + string.Concat(Enumerable.Repeat(Add(39896, "DECK"), 5)), -59865).Players[0];
        Assert.AreEqual(39896u, draco.Hand.Single().Code);
        Assert.AreEqual(4, draco.Deck.Count);
        var ruin = Play(Add(39897, "MZONE") + Add(59865, "EXTRA") + Add(39895, "GRAVE"), -59865).Players[0];
        Assert.AreEqual(39895u, ruin.Hand.Single().Code);
        Assert.IsEmpty(ruin.Grave);
    }

    [Test]
    public void RubidiumStopsOpposingSpellWhileMasterIsPresent()
    {
        var board = Play(Add(39896, "HAND") + Add(59865, "MZONE") + Add(79875, "HAND", 1)
            + Add(39895, "DECK", 1), 0, 79875);
        Assert.IsTrue(board.Players[0].Grave.Any(c => c.Code == 39896));
        Assert.IsTrue(board.Players[1].Grave.Any(c => c.Code == 79875));
    }

    [Test]
    public void RuinMagicianNeedsAndPaysAFemaleCost()
    {
        Play(Add(39897, "HAND") + Add(39896, "DECK"));
        CollectionAssert.DoesNotContain(available, 39897u);
        var side = Play(Add(39897, "HAND") + FemaleWithGraveTrigger(), 39897).Players[0];
        Assert.AreEqual(8000, side.LP, "The cost monster's arrival trigger must not fire.");
        Assert.AreEqual(14558127u, side.Grave.Single().Code);
        Assert.IsTrue(side.MZone.Any(c => c?.Code == 39897));
    }

    [Test]
    public void VindicatorLocksForSearchAndTheFirstPredrawRuleUnlocksAtEndPhase()
    {
        var setup = Opening(59866) + Add(39896, "DECK", 1);
        var side = Play(setup, 39895, -59865, 59865, 59866).Players[0];
        Assert.AreEqual(79875u, side.Hand.Single().Code);
        Assert.IsFalse(side.SZone.Single(c => c != null).FaceUp);
        Assert.IsTrue(events.Any(e => e.id == "duel:59866:search" && e.target == 14558127));
        side = Play(setup, 39895, -59865, 59865, 59866, 0).Players[0];
        Assert.IsTrue(side.SZone.Single(c => c != null).FaceUp);
    }

    [Test]
    public void LeavingUnitSendsTheAssociatedFaceDownHostToItsOwnGrave()
    {
        var setup = Add(39895, "HAND") + Add(59865, "EXTRA") + Add(59866, "EXTRA")
            + Add(14558127, "DECK") + Add(79875, "DECK") + "local cost=" + Add(39896, "HAND") + @"
local removal=Effect.CreateEffect(cost)
removal:SetType(EFFECT_TYPE_IGNITION)
removal:SetRange(LOCATION_GRAVE)
removal:SetOperation(function(e,tp)
    Duel.SendtoGrave(Duel.GetFirstMatchingCard(Era.Rogue.unit,tp,LOCATION_MZONE,0,nil),REASON_EFFECT)
end)
cost:RegisterEffect(removal)
";
        var side = Play(setup, 39895, -59865, 59865, 59866, 39896).Players[0];
        Assert.AreEqual(59866u, side.Extra.Single().Code);
        Assert.IsTrue(side.Grave.Any(c => c.Code == 14558127));
        Assert.IsFalse(side.SZone.Any(c => c != null));
    }

    [Test]
    public void DestroyerBanishmentReturnsAnOpposingHyperdimensionToItsExtraDeck()
    {
        var board = Play(Add(59867, "MZONE") + Bound(0) + Add(59866, "MZONE", 1), 59867);
        Assert.AreEqual(3000, board.Players[0].MZone[0].Attack);
        Assert.AreEqual(59866u, board.Players[1].Extra.Single().Code);
        Assert.IsEmpty(board.Players[1].Removed);
    }

    [Test]
    public void InterdictorRecoversABanishedCardOnce()
    {
        var side = Play(Add(59868, "MZONE") + Bound(0) + Add(39895, "REMOVED"), 59868).Players[0];
        Assert.AreEqual(39895u, side.Hand.Single().Code);
        Assert.IsFalse(side.SZone[0].FaceUp);
    }

    [Test]
    public void StrideRequiresFourBindingsAndBothFirstTurnsThenPreservesMaterial()
    {
        var setup = Add(59869, "EXTRA") + Add(59865, "MZONE") + Add(59866, "MZONE", 0, 1)
            + Add(39896, "DECK") + Add(39896, "DECK", 1) + Bound(0) + Bound(1) + Bound(2);
        Play(setup, 0, 0);
        CollectionAssert.DoesNotContain(available, 59869u);
        setup += Bound(3);
        Play(setup);
        CollectionAssert.DoesNotContain(available, 59869u);
        var side = Play(setup, 0, 0, 59869).Players[0];
        CollectionAssert.Contains(side.MZone.Single(c => c?.Code == 59869).Overlay, 59865u);
        Assert.AreEqual(3500, side.MZone.Single(c => c?.Code == 59866).Attack);
        Assert.AreEqual(4, side.SZone.Count(c => c != null && !c.FaceUp));
        var strides = events.Where(e => e.id == "duel:59869:stride").ToList();
        Assert.AreEqual(4, strides.Count);
        CollectionAssert.AreEqual(new[] { 1, 2, 2, 3 }, strides.Select(e => e.counters).ToArray(),
            "Fall Stride fan-out must mark first (1), middle (2), and last (3) hosts so opening and closing print once.");
    }

    [Test]
    public void RogueEventsHaveZeroPlaceholdersValidUpgradesAndCleanLoc()
    {
        var evDoc = JObject.Parse(File.ReadAllText(Path.Combine(Mod, "Events", "Sex", "EraDuel_nsfw", "EraRogue_Events.json")));
        var loc = JObject.Parse(File.ReadAllText(Path.Combine(Mod, "Events", "Sex", "EraDuel_nsfw", "EraRogue_Events_loc.json")))["Dictionary"]["Entries"];
        var list = (JArray)evDoc["Events"]["list"];
        Assert.AreEqual(61, list.Count);
        var upgraded = new HashSet<string> { "com_sex_P_missionary_force", "com_sex_finger_caress_B_force", "com_sex_oral_kiss_tongue" };
        var usedKeys = new HashSet<string>();
        foreach (var ev in list)
        {
            string id = (string)ev["ID"];
            Assert.IsNotEmpty((string)ev["_comment_eraocg"], $"{id} missing _comment_eraocg");
            var refs = new HashSet<string>(ev["TargetValidators"].SelectMany(tv => tv["refKeys"].Values<string>()));
            var labels = new HashSet<string>(ev["events"].Select(n => (string)n["label"]));
            foreach (var node in ev["events"])
            {
                string line = (string)node["line"];
                if (!string.IsNullOrEmpty(line))
                {
                    usedKeys.Add(line);
                    foreach (string lang in new[] { "zh-cn", "en-us" })
                    {
                        string text = (string)loc[lang][line];
                        Assert.IsNotEmpty(text, $"{id} {lang} {line}");
                        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text, @"\$([a-zA-Z0-9_]+)\.firstname\$"))
                            Assert.IsTrue(refs.Contains(m.Groups[1].Value), $"{id} {lang} {line} references unbound ${m.Groups[1].Value}.firstname$");
                    }
                    Assert.IsFalse(System.Text.RegularExpressions.Regex.IsMatch((string)loc["zh-cn"][line], @"[\u3041-\u3096\u30a1-\u30fa]"), $"{id} kana in {line}");
                }
                string next = (string)node["nextEntryLabel"];
                if (!string.IsNullOrEmpty(next)) Assert.IsTrue(labels.Contains(next), $"{id} missing nextEntryLabel {next}");
                foreach (var opt in node.SelectTokens("$.options[*]"))
                {
                    foreach (var p in opt.SelectTokens("$.apPreviews[*]"))
                    {
                        string com = (string)p["com"];
                        Assert.IsFalse(com.StartsWith("com_eraduel_", StringComparison.Ordinal), $"{id} still uses placeholder {com}");
                        if (upgraded.Contains(com))
                            Assert.IsTrue((bool?)p["ignoreRequireExisting"] == true, $"{id} missing ignoreRequireExisting on upgraded {com}");
                        int segs = opt["apSegmentLines"]?.Count() ?? 0;
                        Assert.Greater(segs, 0, $"{id} missing apSegmentLines");
                        Assert.AreEqual(segs * 3, (int)p["repeat"], $"{id} repeat must equal segments * 3");
                    }
                }
            }
        }
        var zhKeys = ((JObject)loc["zh-cn"]).Properties().Select(p => p.Name).ToHashSet();
        var enKeys = ((JObject)loc["en-us"]).Properties().Select(p => p.Name).ToHashSet();
        CollectionAssert.AreEquivalent(zhKeys, enKeys, "zh-cn and en-us keys must match");
        CollectionAssert.AreEquivalent(usedKeys, zhKeys, "All loc keys must be referenced by EraRogue_Events.json");
    }

    [Test]
    public void RelicsSpendsTheInitialTwoCountersToSearch()
    {
        var side = Play(Add(79875, "HAND") + Add(39895, "DECK"), 79875, 79875).Players[0];
        Assert.AreEqual(39895u, side.Hand.Single().Code);
        Assert.IsEmpty(side.SZone[5].Counters);
    }

    [Test]
    public void OmegaSendsSearchesAndSetsTheOpponent()
    {
        var board = Play(Add(79876, "HAND") + FemaleWithGraveTrigger() + Add(39895, "DECK")
            + Add(39896, "MZONE", 1), 79876);
        Assert.AreEqual(8000, board.Players[0].LP, "The sent monster's arrival trigger must not fire.");
        Assert.IsTrue(board.Players[0].Grave.Any(c => c.Code == 14558127));
        Assert.AreEqual(39895u, board.Players[0].Hand.Single().Code);
        Assert.IsFalse(board.Players[1].MZone[0].FaceUp);
    }

    [Test]
    public void DominationFromHandLocksAndUsesTheOpposingGrave()
    {
        var side = Play(Add(99720, "HAND") + Bound(0) + Add(59865, "MZONE") + Add(59868, "EXTRA")
            + Add(14558127, "GRAVE", 1), 99720).Players[0];
        Assert.IsFalse(side.SZone[0].FaceUp);
        Assert.IsTrue(side.SZone.Any(c => c?.Owner == 1 && c.Code == 14558127));
        Assert.IsTrue(side.MZone.Any(c => c?.Code == 59868));
    }

    [Test]
    public void EdictTransfersHalfUnitAttackWithoutChangingTheUnit()
    {
        var side = Play(Add(99721, "HAND") + Bound(0) + Add(59865, "MZONE") + Add(59868, "MZONE", 0, 1), 99721).Players[0];
        Assert.AreEqual(4250, side.MZone[0].Attack);
        Assert.AreEqual(2500, side.MZone[1].Attack);
        Assert.IsTrue(events.Any(e => e.id == "duel:99721:master" && e.counters == 600));
    }

    [Test]
    public void EdictCannotOverrideIndependentTargetProtection()
    {
        Play(Add(99721, "HAND") + Bound(0) + "local boss=" + Add(59865, "MZONE") + Add(59868, "MZONE", 0, 1) + @"
local protect=Effect.CreateEffect(boss)
protect:SetType(EFFECT_TYPE_SINGLE)
protect:SetCode(EFFECT_CANNOT_BE_EFFECT_TARGET)
protect:SetValue(1)
boss:RegisterEffect(protect)
");
        CollectionAssert.DoesNotContain(available, 99721u);
    }

    [Test]
    public void HyperdimensionRedirectOnlyAppliesWhenLeavingTheField()
    {
        var side = Play("local src=" + Add(39896, "MZONE") + "local extra=" + Add(59866, "EXTRA")
            + "local back=" + Add(59867, "SZONE") + @"
local e=Effect.CreateEffect(src)
e:SetType(EFFECT_TYPE_IGNITION)
e:SetRange(LOCATION_MZONE)
e:SetOperation(function() Duel.SendtoGrave(Group.FromCards(extra,back),REASON_EFFECT) end)
src:RegisterEffect(e)
", 39896).Players[0];
        Assert.AreEqual(59866u, side.Grave.Single().Code);
        Assert.AreEqual(59867u, side.Extra.Single().Code);
    }

    [Test]
    public void PresetPlaysToCompletion()
    {
        // The preset also uses Metal Invasion - Assault and Dragonmaid Chamber.
        foreach (string module in new[] { "EraMIA", "EraDragonmaid" })
            OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(Mod, "Cards", "ERAOCG_nsfw", module + ".json")));
        var deck = JObject.Parse(File.ReadAllText(Path.Combine(Mod, "Presets", "Decks", "ERAOCG", "EraRogue.json")));
        uint[] Expand(string zone) => deck[zone].SelectMany(c => Enumerable.Repeat((uint)c["id"], (int)c["copies"])).ToArray();
        var main = Expand("main");
        var extra = Expand("extra");
        EraCatalogChecks.CheckPresetSize(main.Length, extra.Length, "EraRogue");
        var all = main.Concat(extra).Distinct().ToArray();
        foreach (uint code in all) Assert.IsTrue(OcgDuelHost.Supports(code), code.ToString());
        using var host = new OcgDuelHost(59865, new[] { main, main.ToArray() }, new[] { extra, extra.ToArray() },
            0, true, true, genders: OcgDuelHost.GenderTable(all, null));
        host.Level[0] = host.Level[1] = OcgBotLevel.Simple;
        for (int i = 0; i < 4000 && !host.Finished; i++) host.Step();
        Assert.IsNull(host.Error);
        Assert.IsTrue(host.Finished, "Rogue mirror failed to finish within 4000 steps.");
    }
}
