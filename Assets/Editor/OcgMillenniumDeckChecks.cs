using NUnit.Framework;
using System.Linq;

public static class OcgMillenniumDeckChecks
{
    // Resolve Noa first, then return Koyuki. Toki must come from a Spell & Trap Zone for Abi-Eshuh.
    const string NoaToAkane = "T6005 T6006 P6002 P6005 A6002 P6003 A6003 T6003 P6002 A6002 ";
    const string AbiEshuh = "S16003 P6006,6003 T6006 P6006";

    [Test]
    public static void AsunaAndDiscardKeepRationalistLive()
    {
        BlueArchiveRoute.Check("Millennium", 0, new[] { 6000, 97268402, 14558127, 10045474, 24299458 },
            "A6000 T6000 P6001 A6001 P97268402 A6001 T6001 P85900 " +
            "S6005 P6000,6001 P6000 A6000 S6006 P6005,6000 " + NoaToAkane + AbiEshuh);
    }

    [Test]
    public static void LurrieProvidesMaterialBeforeKarinLocksSummons()
    {
        var board = BlueArchiveRoute.Check("Millennium", 1, new[] { 6000, 97651498, 14558127, 10045474, 97268402 },
            "A6000 T6000 P6001 A6001 P97651498 A6001 T6001 P65900 A65900 P6004 " +
            "S6005 P6000,97651498 P6000 A6000 S6006 P6005,6000 " + NoaToAkane +
            "S6008 P6006,6002 T6006 P6006",
            "E N6000 T6008 P6004 P6003 T6004 Y P6000");
        Assert.IsTrue(board.Players[0].SZone.Any(c => c?.Code == 6003 && c.FaceUp));
        Assert.IsTrue(board.Players[0].MZone.Any(c => c?.Code == 6004 && c.Level == 9));
        Assert.IsTrue(board.Players[1].MZone.Single(c => c?.Code == 6000).Disabled);
    }

    [Test]
    public static void KagariRecyclesDronesAndKeepsKarinOnField()
    {
        BlueArchiveRoute.Check("Millennium", 2, new[] { 63166095, 6000, 14558127, 10045474, 97268402 },
            "A63166095 P52340444 A52340444 S63288573 P52340445 T63288573 P52340444 A52340444 " +
            "N6000 T6000 P6001 S6005 P63288573,6000 P6001 A6001 T6001 P85900 " +
            "S6006 P6005,52340445 " + NoaToAkane + AbiEshuh);
    }
}
