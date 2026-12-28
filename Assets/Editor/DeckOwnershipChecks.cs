using System;
using System.Linq;
using System.Reflection;
using MistEra.Duels;
using Newtonsoft.Json;
using NUnit.Framework;

public static class DeckOwnershipChecks
{
    public static void Run()
    {
        var catalog = DuelCatalog.Current;
        var main = catalog.AllCards.First(c => DuelDecks.Deckable(c) && c.recipe == null &&
            c.id != DeckCatalog.PlayerCardId && c.alternateArt?.Length > 0);
        var extra = catalog.AllCards.First(c => DuelDecks.Deckable(c) && c.recipe != null);
        string json = $@"{{
            ""main"":[{{""id"":{main.alternateArt[0]},""copies"":2}}],
            ""extra"":[{{""id"":{extra.id},""copies"":1}}],
            ""side"":[{{""id"":{main.id},""copies"":1}}]
        }}";
        var draft = catalog.Preview(json);
        var avatar = catalog.AllCards.FirstOrDefault(c => c.id == DeckCatalog.PlayerCardId);
        if (avatar != null) Assert.IsTrue(draft.Add(avatar));
        var deck = Snapshot(draft);
        string unchanged = deck.json;
        Assert.IsFalse(deck.legal, "An incomplete draft must still report ownership requirements.");
        var empty = new CardCollection();
        Assert.AreEqual(DeckOwnership.Enabled, DeckOwnership.Missing(deck, catalog, empty, false, 0).Any());
        Assert.AreEqual(0, empty.Count(main.id));
        Assert.IsFalse(deck.legal, "Bypassing possession must not bypass deck size rules.");
        CollectionAssert.AreEquivalent(new[] { (main.id, 3), (extra.id, 1) },
            DeckOwnership.Shortages(deck, catalog, empty).ToArray());
        Assert.IsFalse(DeckOwnership.Missing(deck, catalog, empty, true, 0).Any(), "Practice");
        Assert.IsFalse(DeckOwnership.Missing(deck, catalog, empty, false, 1).Any(), "Opponent");

        var owned = JsonConvert.DeserializeObject<CardCollection>(
            $@"{{""copies"":{{""{main.id}"":3,""{extra.id}"":1}}}}");
        Assert.IsFalse(DeckOwnership.Missing(deck, catalog, owned, false, 0).Any());
        // The same preset can be used again without reserving a single copy.
        Assert.IsFalse(DeckOwnership.Missing(deck, catalog, owned, false, 0).Any());
        Assert.AreEqual(3, owned.Count(main.id));
        JsonConvert.PopulateObject($@"{{""copies"":{{""{main.id}"":2}}}}", owned);
        Assert.AreEqual((main.id, 1), DeckOwnership.Shortages(deck, catalog, owned).Single());
        Assert.AreEqual(2, DeckOwnership.Shortages(deck, catalog, empty).Count());
        Assert.AreEqual(DeckOwnership.Enabled, DeckOwnership.Missing(deck, catalog, owned, false, 0).Any());
        Assert.AreEqual(2, owned.Count(main.id));
        Assert.AreEqual(unchanged, deck.json);

        const int raye = 26077387;
        var edited = Snapshot(catalog.Preview($@"{{
            ""main"":[{{""id"":{raye},""copies"":1}}],
            ""extra"":[],
            ""side"":[{{""id"":{raye},""copies"":1,""uuid"":""{Guid.NewGuid():D}"",
                ""overrides"":{{""attribute"":""LIGHT""}}}}]
        }}"));
        Assert.AreEqual((raye, 2), DeckOwnership.Shortages(edited, catalog, empty).Single());
        Assert.AreEqual(DeckOwnership.Enabled, DeckOwnership.Missing(edited, catalog, empty, false, 0).Any());
    }

    static DuelDecks.Entry Snapshot(DuelDecks.Draft draft) =>
        (DuelDecks.Entry)Activator.CreateInstance(typeof(DuelDecks.Entry),
            BindingFlags.NonPublic | BindingFlags.Instance, null,
            new object[] { "Ownership", true, draft.Json(), draft, null, null, false }, null);
}
