using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public sealed class OcgIllusionEyesChecks : OcgSwarmEyesScenario
{
    protected override string Module => "EraIllusionEyes";

    [Test]
    public void DollRequiresThreeBanishableCardsIncludingItself()
    {
        var setup = Add(88001, "GRAVE") + Add(88006, "GRAVE") + Add(88004, "EXTRA")
            + Add(88003, "HAND") + Add(88002, "HAND");
        Play(setup);
        CollectionAssert.DoesNotContain(available, 88001u);
        var side = Play(setup + Add(88007, "GRAVE"), 88001).Players[0];
        Assert.AreEqual(3, side.RemovedCount);
        Assert.IsTrue(side.MZone.Any(c => c?.Code == 88004));
    }

    [Test]
    public void RotorSummonsFromTheOpposingDeckOrMakesItsControllerDiscard()
    {
        var setup = Add(88002, "HAND") + Add(88003, "MZONE") + Add(88011, "HAND");
        var board = Play(setup + Add(39962, "DECK", 1), 88002);
        Assert.IsTrue(board.Players[1].MZone.Any(c => c?.Code == 39962));
        Assert.AreEqual(1, board.Players[0].HandCount);
        var bound = Play(setup + Add(39962, "DECK", 1), 88002, 88002);
        Assert.IsTrue(bound.Players[0].SZone.Any(c => c?.Code == 88002));
        Assert.IsTrue(bound.Players[0].Grave.Any(c => c.Code == 88003));
        Assert.IsTrue(events.Any(ev => ev.id == "duel:88002:bind" && ev.target == 39962));
        Assert.IsTrue(Play(setup, 88002).Players[0].Grave.Any(c => c.Code == 88011));
    }

    [Test]
    public void NoFaceDiscardsToSetEyeOfLustfulIllusions()
    {
        var side = Play(Add(88003, "HAND") + Add(88010, "DECK"), 88003).Players[0];
        Assert.IsTrue(side.Grave.Any(c => c.Code == 88003));
        Assert.IsTrue(side.SZone.Any(c => c?.Code == 88010 && !c.FaceUp));
    }

    [Test]
    public void BoxGivesTheOpponentAMonsterAndSearchesRelinquishedSupport()
    {
        var board = Play(Add(88004, "MZONE") + Add(88007, "DECK") + Add(39961, "DECK", 1), 88004);
        Assert.IsTrue(board.Players[0].Hand.Any(c => c.Code == 88007));
        Assert.IsTrue(board.Players[1].MZone.Any(c => c?.Code == 39961));
    }

    [Test]
    public void RestrictAndResonanceOnlyCountTheirOwnAbsorbedMonsters()
    {
        var setup = Add(88005, "MZONE") + Add(88008, "SZONE");
        var shield = Add(88007, "SZONE", 0, 1).Replace("POS_FACEUP_ATTACK", "POS_FACEDOWN");
        var protectedSide = Play(setup + shield + Add(59565, "EXTRA"), 88007).Players[0];
        Assert.IsTrue(protectedSide.SZone.Any(c => c?.Code == 59565));
        Assert.AreEqual(0, protectedSide.MZone[0].Attack);
        var side = Play(setup + Add(88003, "HAND") + Add(39962, "GRAVE", 1), 88003).Players[0];
        Assert.AreEqual(1050, side.MZone[0].Attack);
        Assert.AreEqual(1750, side.MZone[0].Defense);
    }

    [Test]
    public void OfficialRelinquishedFusionUsesRestrictsOwnEquipEffect()
    {
        var side = Play(Add(88005, "MZONE") + Add(88008, "SZONE") + Add(78063197, "GRAVE")
            + Add(39962, "MZONE", 1), 78063197).Players[0];
        Assert.IsTrue(side.SZone.Any(c => c?.Code == 39962));
        Assert.AreEqual(1050, side.MZone[0].Attack);
        Assert.AreEqual(1750, side.MZone[0].Defense);
    }

    [Test]
    public void KuribohNeedsAnAllyOtherThanItsOwnName()
    {
        var setup = Add(88006, "HAND");
        Play(setup + Add(88006, "MZONE"));
        CollectionAssert.DoesNotContain(available, 88006u);
        Assert.IsTrue(Play(setup + Add(88001, "MZONE"), 88006).Players[0].MZone.Any(c => c?.Code == 88006));
    }

    [Test]
    public void ShieldNeedsFourBanishedCardsAndDestruction()
    {
        var setup = Add(88007, "GRAVE") + Add(88006, "MZONE") + Add(88006, "DECK")
            + Add(88006, "REMOVED") + Add(88002, "REMOVED") + Add(88003, "REMOVED");
        Play(setup);
        CollectionAssert.DoesNotContain(available, 88007u);
        var side = Play(setup + Add(88001, "REMOVED"), 88007).Players[0];
        Assert.AreEqual(0, side.RemovedCount);
        Assert.AreEqual(1, side.HandCount);
        Assert.IsTrue(side.Grave.Any(c => c.Code == 88006));
    }

    [Test]
    public void ResonancePaysHalfLifeAndExcludesDuplicateMillenniumNames()
    {
        var side = Play(Add(88008, "HAND") + Add(88001, "MZONE") + Add(88001, "DECK") + Add(88007, "DECK"), 88008).Players[0];
        Assert.AreEqual(4000, side.LP);
        Assert.AreEqual(88007u, side.Hand.Single().Code);
    }

    [Test]
    public void OfferingGeneratesThreePersistentMoonMaidensInSeparateZones()
    {
        var board = Play(Add(88009, "HAND") + Add(88003, "DECK"), 88009);
        var other = board.Players[1];
        Assert.AreEqual(188009u, other.Hand.Single().Code);
        Assert.AreEqual(188009u, other.Deck.Single().Code);
        Assert.AreEqual(188009u, other.Grave.Single().Code);
        Assert.AreEqual(88003u, board.Players[0].Hand.Single().Code);
        Assert.IsTrue(events.Any(ev => ev.id == "duel:88009:generate"));
    }

    [Test]
    public void TrapsCannotDeclareADummyOrInterceptWithoutAnAttack()
    {
        var setup = Add(88008, "SZONE") + Add(88005, "MZONE") + Add(39962, "DECK", 1)
            + Add(88010, "SZONE", 0, 1).Replace("POS_FACEUP_ATTACK", "POS_FACEDOWN")
            + Add(88011, "SZONE", 0, 2).Replace("POS_FACEUP_ATTACK", "POS_FACEDOWN");
        Play(setup);
        CollectionAssert.DoesNotContain(available, 88010u);
        CollectionAssert.DoesNotContain(available, 88011u);
    }

    [Test]
    public void SpendingFourCountersReplacesRestrictWithoutReturningItToExtra()
    {
        var side = Play("local host=" + Add(88005, "MZONE") + "host:AddCounter(0x1e43,4)\n" + Add(39962, "DECK", 1), 0).Players[0];
        Assert.IsTrue(side.MZone.Any(c => c?.Code == 188005));
        Assert.AreEqual(0, side.DeckCount + side.ExtraCount + side.GraveCount + side.HandCount + side.RemovedCount);
        Assert.IsTrue(events.Any(ev => ev.id == "duel:88005:awaken"));
    }

    [Test]
    public void MimicPrincessScalesFromBanishedMonstersOnBothSides()
    {
        var side = Play(Add(188005, "MZONE") + Add(39960, "REMOVED") + Add(39961, "REMOVED", 1)
            + Add(88011, "REMOVED")).Players[0];
        Assert.AreEqual(1000, side.MZone[0].Attack);
        Assert.AreEqual(1000, side.MZone[0].Defense);
    }

    [Test]
    public void MaidenRequiresARepresentedHolderFacingMaster()
    {
        var setup = Add(188009, "HAND") + Add(88005, "MZONE");
        Play(setup);
        CollectionAssert.DoesNotContain(available, 188009u);
        Play("EraMasterPlayer=1\nEraDuelistCode={[0]=39961}\n" + setup);
        CollectionAssert.Contains(available, 188009u);
    }

    [Test]
    public void IllusionEyesEventsHaveZeroPlaceholdersValidSegmentsAndLocParity()
    {
        var dir = Path.Combine(Mod, "Events", "Sex", "EraDuel_nsfw");
        var evDoc = JObject.Parse(File.ReadAllText(Path.Combine(dir, "EraIllusionEyes_Events.json")));
        var locDoc = JObject.Parse(File.ReadAllText(Path.Combine(dir, "EraIllusionEyes_Events_loc.json")))["Dictionary"]["Entries"];
        var list = (JArray)evDoc["Events"]["list"];
        Assert.AreEqual(22, list.Count);
        foreach (JObject ev in list)
        {
            string id = (string)ev["ID"];
            Assert.IsNotEmpty((string)ev["_comment"], id);
            Assert.IsNotEmpty((string)ev["_comment_eraocg"], id);
            foreach (var opt in ev.SelectTokens("$.events[*].options[*]"))
            {
                var previews = opt["apPreviews"] as JArray;
                if (previews == null) continue;
                var segs = (JArray)opt["apSegmentLines"];
                Assert.IsNotNull(segs, id);
                foreach (JObject p in previews)
                {
                    string com = (string)p["com"];
                    Assert.IsFalse(com.StartsWith("com_eraduel_"), $"{id} still references placeholder {com}");
                    Assert.AreEqual(segs.Count * 3, (int)p["repeat"], $"{id} {com} repeat != segments*3");
                    if (com == "com_sex_oral_kiss_tongue")
                        Assert.IsTrue((bool?)p["ignoreRequireExisting"] == true, $"{id} missing ignoreRequireExisting");
                }
            }
            foreach (var node in ev["events"])
            {
                string key = (string)node["line"];
                if (string.IsNullOrEmpty(key)) continue;
                string zh = (string)locDoc["zh-cn"][key];
                string en = (string)locDoc["en-us"][key];
                Assert.IsNotEmpty(zh, $"{id} zh-cn {key}");
                Assert.IsNotEmpty(en, $"{id} en-us {key}");
                Assert.IsFalse(Regex.IsMatch(zh, @"[\u3041-\u3096\u30a1-\u30fa]"), $"{id} kana in zh-cn {key}");
            }
        }
    }
}
