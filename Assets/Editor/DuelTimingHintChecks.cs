using System;
using System.Reflection;
using MistEra.Duels;
using NUnit.Framework;

public static class DuelTimingHintChecks
{
    static readonly Type Hints = typeof(DuelAbility).Assembly.GetType("MistEra.Duels.DuelTimingHints", true);
    const BindingFlags Flags = BindingFlags.Static | BindingFlags.NonPublic;

    // Probe each bit separately so a wider mask cannot pass with the right single positive.
    [TestCase(21744288, "summon", 0, 4)]
    [TestCase(36609519, "revive", 0, 4)]
    [TestCase(9205574, "revive", 0, 4)]
    [TestCase(32756828, "destroy", 0, 0x1c4)]
    [TestCase(32756828, "place", 0x20, 0x20)]
    [TestCase(32756828, "activate", 0, 0)]
    [TestCase(10045474, "hand", 0, 0x1c0)]
    [TestCase(10045474, "set", 0, 0x1c0)]
    [TestCase(20508881, "draw", 1, 0x21)]
    [TestCase(20508881, "search", 1, 0x21)]
    [TestCase(24299458, "disable", 0x2000, 0x21c0)]
    [TestCase(43262273, "banish", 0, 0x200000)]
    [TestCase(78888899, "swapIn", 0, 0x1e0)]
    [TestCase(78888899, "deployFromBackRow", 0, 4)]
    [TestCase(98338152, "anchor", 0, 0)]
    [TestCase(0, "unhinted", 0, 0)]
    public static void MatchesControllerRelativeTiming(int card, string ability, int expectedOwn, int expectedOther)
    {
        var matches = (Func<int, string, uint, uint, bool>)Hints.GetMethod("Matches", Flags)
            .CreateDelegate(typeof(Func<int, string, uint, uint, bool>));
        Assert.IsFalse(matches(card, ability, 0, 0));
        for (uint mask = 1; mask != 0; mask <<= 1)
        {
            Assert.AreEqual((expectedOwn & mask) != 0, matches(card, ability, mask, 0), $"Own mask {mask:X}");
            Assert.AreEqual((expectedOther & mask) != 0, matches(card, ability, 0, mask), $"Other mask {mask:X}");
        }
    }

    [TestCase(94145021, "lock", true)]
    [TestCase(21522601, "reveal", true)]
    [TestCase(21522601, "negate", false)]
    [TestCase(29948294, "recover", true)]
    [TestCase(29948294, "search", false)]
    [TestCase(33854624, "endSearch", true)]
    [TestCase(33854624, "summon", false)]
    [TestCase(0, "unhinted", false)]
    public static void DistinguishesEventOffersFromFreeChain(int card, string ability, bool expected)
    {
        Assert.AreEqual(expected, Hints.GetMethod("IsEventResponse", Flags)
            .Invoke(null, new object[] { card, ability }));
    }
}
