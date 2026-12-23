using System.Collections.Generic;
using System.IO;
using System.Linq;
using MistEra.Duels.Ocg;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

public sealed class OcgKaikanjuChecks : OcgConvertedCardFixture
{
    protected override string Module => "Kaikanju";
    const uint Female = 14558127;
    const uint Malice = 0x1e47;

    [TestCase(39890, 79740), TestCase(79740, 39890), TestCase(79741, 79742), TestCase(79742, 79740)]
    public void SearchesForTheEligibleCard(int source, int result)
    {
        var p = Run(Add((uint)source, "HAND") + Add((uint)result, "DECK"), (uint)source).Players[0];
        Assert.AreEqual(result, p.Hand.Single().Code);
    }

    [TestCase(39891), TestCase(39892), TestCase(39893), TestCase(39894)]
    public void SummonFromHandPaysOneOtherKaikanju(int monster)
    {
        var p = Run(Add((uint)monster, "HAND") + Add(79740, "HAND") + Add(Female, "MZONE", 1), (uint)monster).Players[0];
        Assert.IsTrue(p.MZone.Any(tc => tc != null && tc.Code == monster));
        Assert.AreEqual(79740, p.Grave.Single().Code);
        Assert.IsEmpty(p.Hand);
    }

    [Test]
    public void AwakeningTurnsTheTargetToDefenseAndRemovesItsDefense()
    {
        var tc = Run(Add(39893, "MZONE") + Add(Female, "MZONE", 1), 39893).Players[1].MZone[0];
        Assert.IsFalse(tc.Attacking);
        Assert.AreEqual(0, tc.Defense);
    }

    [Test]
    public void EyesAwakeningDropsItsAttackToZero()
    {
        Assert.AreEqual(0, Run(Add(39894, "MZONE"), 39894).Players[0].MZone[0].Attack);
    }

    [Test]
    public void LureReturnsBothCardsAfterRevivingFemale()
    {
        var b = Run(Add(79743, "HAND") + Add(39890, "GRAVE") + Add(Female, "GRAVE", 1) +
            Add(39891, "MZONE", 1) + Add(79740, "HAND"), 79743);
        Assert.AreEqual(39890, b.Players[0].Hand.Single().Code);
        Assert.AreEqual(39891, b.Players[1].Hand.Single().Code);
        var revived = b.Players[1].MZone.Single(tc => tc != null);
        Assert.AreEqual(Female, revived.Code);
        Assert.IsFalse(revived.Attacking);
        Assert.IsTrue(revived.Disabled);
    }

    [Test]
    public void ForcedTransformationUsesTheMaleMonstersStatsAndName()
    {
        var b = Run(Add(79744, "HAND") + Add(39890, "HAND") + Add(39891, "MZONE", 1) + Add(59770, "EXTRA"), 79744);
        var model = b.Players[1].MZone.Single(tc => tc != null);
        Assert.AreEqual(59770, model.Code);
        Assert.AreEqual(39891, model.CurrentCode);
        Assert.AreEqual(3000, model.Attack);
        Assert.AreEqual(2500, model.Defense);
        Assert.AreEqual(39890, b.Players[0].Removed.Single().Code);
    }

    [Test]
    public void WingsBanishesTheSourceFaceDownWithoutDisablingItsModel()
    {
        var b = Run(Add(79745, "HAND") + Add(39890, "HAND") + Add(Female, "DECK") + Add(59770, "EXTRA"), 79745);
        var model = b.Players[1].MZone.Single(tc => tc != null);
        Assert.AreEqual(59770, model.Code);
        Assert.AreEqual(Female, model.CurrentCode);
        Assert.AreEqual(2000, model.Attack);
        Assert.AreEqual(2300, model.Defense);
        Assert.IsFalse(b.Players[0].Removed.Single().FaceUp);
    }

    [Test]
    public void WingsRevivesQueenAndCountsMaleMonstersInGrave()
    {
        var p = Run(Add(79745, "GRAVE") + Add(39891, "GRAVE") + Add(Female, "GRAVE", 1)
            + Add(59771, "GRAVE"), 79745).Players[0];
        var q = p.MZone.Single(tc => tc != null);
        Assert.AreEqual(59771, q.Code);
        Assert.AreEqual(Female, q.CurrentCode);
        Assert.AreEqual(Malice | (2u << 16), q.Counters.Single());
        Assert.AreEqual(3000, q.Attack);
        Assert.AreEqual(3000, q.Defense);
    }

    [Test]
    public void EmergencyPlantMovesToOpponentBackRowWithThreeCounters()
    {
        var p = Run(Add(99615, "HAND"), 99615).Players[1];
        var t = p.SZone.Single(tc => tc != null);
        Assert.AreEqual(199615, t.Code);
        Assert.AreEqual(0x20002, t.Type);
        Assert.AreEqual(Malice | (3u << 16), t.Counters.Single());
        Assert.IsTrue(p.MZone.All(tc => tc == null));
    }

    [Test]
    public void GuidanceMovesDestroyedFemaleIntoOpposingBackRow()
    {
        var p = Run(Add(99616, "HAND") + Add(39891, "MZONE") + Add(Female, "MZONE", 1), 99616).Players[1];
        Assert.AreEqual(Female, p.SZone.Single(tc => tc != null).Code);
        Assert.IsTrue(p.MZone.All(tc => tc == null));
        Assert.IsTrue(events.Any(ev => ev.id == "duel:99616:capture" && ev.actor == 39891 && ev.recipient == Female));
    }

    [Test]
    public void KaikanjuEventsUseStandardizedApPreviewsAndRetainedStubs()
    {
        var path = Path.Combine(Application.dataPath, "..", "Mods", "OcgScriptsEra", "Events", "Sex", "EraDuel_nsfw", "EraKaikanju_Events.json");
        var list = (JArray)JObject.Parse(File.ReadAllText(path))["Events"]["list"];
        Assert.AreEqual(25, list.Count);
        var stubs = new HashSet<string>();
        var upgraded = new HashSet<string> { "com_sex_finger_caress_B_force", "com_sex_oral_kiss_tongue", "com_sex_P_missionary_force" };
        int forcedCount = 0, hypnotisedCount = 0, silentBranches = 0, milestonesOnlyOpts = 0;
        foreach (var ev in list)
        {
            var id = (string)ev["ID"];
            Assert.IsNotEmpty((string)ev["_comment"], id);
            Assert.IsNotEmpty((string)ev["_comment_eraocg"], id);
            Assert.IsEmpty(ev.SelectTokens("$..Results[?(@.Type=='ExecuteAPOnSingleChara')]"), $"{id} legacy ExecuteAPOnSingleChara");
            var silentLabels = new HashSet<string>();
            var flushedLabels = new HashSet<string>();
            var portraitFromApLabels = new HashSet<string>();
            foreach (var node in ev["events"])
            {
                var lbl = (string)node["label"];
                var portraitFromAp = (string)node["UISpec"]?["portraitFromAP"];
                if (!string.IsNullOrEmpty(portraitFromAp))
                {
                    portraitFromApLabels.Add(portraitFromAp);
                    Assert.IsNotEmpty((string)node["UISpec"]?["portraitRefKey"], $"{id}.{lbl} portraitFromAP missing portraitRefKey");
                }
                foreach (var res in node.SelectTokens("$.Results[*]"))
                    if ((string)res["Type"] == "FlushAPReport")
                        flushedLabels.Add((string)res["arguments"][0]);
                bool nodeSilent = false;
                foreach (var opt in node.SelectTokens("$.options[*]"))
                {
                    if ((bool?)opt["apSilent"] == true) nodeSilent = true;
                    if ((string)opt["apKojoMode"] == "MilestonesOnly") milestonesOnlyOpts++;
                    var previews = opt["apPreviews"] as JArray;
                    if (previews == null) continue;
                    var segs = (JArray)opt["apSegmentLines"];
                    foreach (var p in previews)
                    {
                        var com = (string)p["com"];
                        Assert.AreEqual(segs.Count * 3, (int)p["repeat"], $"{id} {com}");
                        if (upgraded.Contains(com))
                            Assert.IsTrue((bool?)p["ignoreRequireExisting"] == true, $"{id} {com} missing ignoreRequireExisting");
                        if (com.StartsWith("com_eraduel_"))
                            stubs.Add(com);
                        var ctags = p["comTags"]?.Values<string>().ToArray() ?? System.Array.Empty<string>();
                        var dtags = p["doerTags"]?.Values<string>().ToArray() ?? System.Array.Empty<string>();
                        var rtags = p["receiverTags"]?.Values<string>().ToArray() ?? System.Array.Empty<string>();
                        if (ctags.Contains("forced"))
                        {
                            forcedCount++;
                            Assert.AreNotEqual("skip", (string)p["permissions"], $"{id}.{lbl} forced AP must not skip permissions");
                            if ((string)p["receiver"] == "none")
                                CollectionAssert.Contains(dtags, "raped", $"{id}.{lbl} forced solo AP");
                            else
                                Assert.IsTrue((dtags.Contains("rape") && rtags.Contains("raped")) || (dtags.Contains("raped") && rtags.Contains("rape")), $"{id}.{lbl} forced paired AP");
                        }
                        if (dtags.Contains("hypnotised") || rtags.Contains("hypnotised"))
                        {
                            hypnotisedCount++;
                            Assert.IsFalse(ctags.Contains("forced"), $"{id}.{lbl} hypnotised AP must not also be forced");
                        }
                    }
                }
                if (nodeSilent)
                {
                    silentLabels.Add(lbl);
                    silentBranches++;
                }
            }
            foreach (var s in silentLabels)
                Assert.IsTrue(flushedLabels.Contains(s), $"{id} silent branch {s} missing FlushAPReport");
            foreach (var pf in portraitFromApLabels)
                Assert.IsTrue(silentLabels.Contains(pf), $"{id} portraitFromAP {pf} not apSilent");
        }
        CollectionAssert.AreEquivalent(new[] { "com_eraduel_vore_sacrifice", "com_eraduel_semen_shower" }, stubs);
        Assert.AreEqual(139, forcedCount);
        Assert.AreEqual(18, hypnotisedCount);
        Assert.AreEqual(119, silentBranches);
        Assert.AreEqual(95, milestonesOnlyOpts);
    }
}
