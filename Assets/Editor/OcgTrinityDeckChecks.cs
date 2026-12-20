using NUnit.Framework;
using System.Linq;

public static class OcgTrinityDeckChecks
{
    [Test]
    public static void TeleportRecoversOgreAndSetsUpGossipShadow()
    {
        BlueArchiveRoute.Check("Trinity", 0, new[] { 67723438, 6017, 14558127, 10045474, 24224830 },
            "A67723438 P59438930 A6017 P59438930 T6017 P6010 " +
            "A6010 P6011 T6011 P6010 S6019 P6017,6010,106010 T6019 P65908 " +
            "A6010 N6010 S71166481 P6010,6010 A65908");
    }

    [Test]
    public static void SweetFruitSeiaRecoversMashiroAtEndPhase()
    {
        BlueArchiveRoute.Check("Trinity", 1, new[] { 65908, 6017, 14558127, 10045474, 24299458 },
            "A65908 A6017 P65908 T6017 T65908 P6019 P6018 P6010 " +
            "A6010 P6011 T6011 P6012 S6019 P6017,6010,106010 T6019 P65909 " +
            "A65909 P6020 P6019,6018,6012 T6020 P6019 A65908 E T6020 P6011");
    }

    [Test]
    public static void IchikaAndMariSetUpNagisaWithSakurakoInGrave()
    {
        var board = BlueArchiveRoute.Check("Trinity", 2, new[] { 6010, 6017, 14558127, 10045474, 24224830 },
            "N6010 A6010 P6011 T6011 P6012 A6017 P6010 T6017 P6014 " +
            "S6019 P6017,6014,106010 T6019 P65909 A65909 P6021 P6019,6010,6012 T6021",
            "E P6019 P6020 P6019,6015,6018 T6020 P6019").Players[0];
        Assert.IsTrue(board.SZone.Any(c => c?.Code == 6021 && c.FaceUp));
        Assert.IsTrue(board.SZone.Any(c => c?.Code == 6020 && c.FaceUp));
        Assert.IsTrue(board.MZone.Any(c => c?.Code == 6019 && c.FaceUp));
        Assert.AreEqual(4, board.Hand.Count, "Nagisa draws one card in the next Standby Phase");
    }
}
