using NUnit.Framework;
using System.Linq;

public static class OcgGehennaDeckChecks
{
    // The other four cards are deliberately unused. Akari supplies both Rank 6 pairs.
    static readonly int[] AkariHand = { 6025, 14558127, 10045474, 40366667, 24299458 };
    const string AkariLine =
        "N6025 A6025 P6026 T6026 A6026 P6027 P6027 T6027 " +
        "S6033 P6025,6026 A6033 P6025 P65916 A6027 P6025 P6025 T6025 " +
        "A65916 P6029 T6029 P65917 A6029 P65917 A65917 P6025 " +
        "S79559912 P6027,6029 S6034 P65916 T6033 T6034";

    [Test]
    public static void AkariToHina()
    {
        var board = BlueArchiveRoute.Check("Gehenna", 0, AkariHand, AkariLine).Players[0];
        var hina = board.MZone.Single(c => c?.Code == 6034);
        Assert.AreEqual(6, hina.Overlay.Count);
        Assert.IsTrue(board.SZone.Any(c => c?.Code == 106030 && c.FaceUp));
        Assert.AreEqual(6100, hina.Attack, "3000 base + six materials × 500 + Hot Spring Token");
        CollectionAssert.Contains(board.MZone.Single(c => c?.Code == 6033).Overlay, 100050u);
    }

    [Test]
    public static void HinaEndPhase()
    {
        var board = BlueArchiveRoute.Check("Gehenna", 1, AkariHand, AkariLine + " E T6034 P6028,6030").Players[0];
        foreach (uint id in new uint[] { 6028, 6030 })
            CollectionAssert.AreEqual(new uint[] { 100050 }, board.MZone.Single(c => c?.Code == id).Overlay);
        Assert.AreEqual(2, board.MZone.Single(c => c?.Code == 79559912).Overlay.Count);
        Assert.AreEqual(2, board.MZone.Single(c => c?.Code == 6033).Overlay.Count);
    }

    [Test]
    public static void MeguToKasumi()
    {
        BlueArchiveRoute.Check("Gehenna", 2, new[] { 6029, 14558127, 10045474, 40366667, 24299458 },
            "N6029 T6029 P65916 A6029 P65916 S6030 P6029");
    }

    [Test]
    public static void ChinatsuToAkoAndFinale()
    {
        BlueArchiveRoute.Check("Gehenna", 3, new[] { 6031, 14558127, 10045474, 40366667, 24299458 },
            "A6031 P6032 A6032 P6032 T6031 P24299458 S6033 P6031,6032 A6033 P6031 P85905 B85905");
    }
}
