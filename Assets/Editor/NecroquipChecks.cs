using System.Collections.Generic;
using System.Linq;
using MistEra.Duels;
using NUnit.Framework;

public static class NecroquipChecks
{
    private const int Princess = 93860227, Lacrima = 28803166, Requiem = 2463794, Engraver = 60764609,
        Desirae = 82135803, MaxxC = 23434538, Tract = 98567237, Screams = 67100549;

    public static void Run(CardsDB db)
    {
        CheckSummonMaterials(db);
        CheckTriggerOnCost(db);
        CheckTriggerSources(db);
        CheckTriggerChoices(db);
    }

    private static int Hand(DuelState s, int player) =>
        Enumerable.Range(0, s.Count).Count(i => s.Zone(i) == CardZone.Hand && s.Controller(i) == player);

    private static bool Offers(DuelState s, int player, int source, int index)
    {
        var offers = new List<Activation>();
        s.CollectActivations(player, offers);
        return offers.Any(o => o.source == source && o.abilityIndex == index);
    }

    // A Fiend monster with a monster equipped, plus a Fiend in hand.
    private static DuelState EquippedBoard(CardsDB db, out int lacrima, out int requiem, out int princess)
    {
        var s = new DuelState(db);
        lacrima = s.Add(Lacrima, 0, CardZone.Monster);
        requiem = s.Add(Requiem, 0, CardZone.Graveyard);
        Assert.IsTrue(s.TryActivate(0, requiem, 1, target: lacrima) && s.ResolveTop());
        Assert.AreEqual(lacrima, s.EquippedTo(requiem));
        princess = s.Add(Princess, 0, CardZone.ExtraDeck);
        return s;
    }

    private static void CheckSummonMaterials(CardsDB db)
    {
        int lacrima, requiem, princess;
        var s = new DuelState(db);
        int bare = s.Add(Lacrima, 0, CardZone.Monster);
        int handFiend = s.Add(Engraver, 0, CardZone.Hand);
        int spareFiend = s.Add(Engraver, 0, CardZone.Hand);
        princess = s.Add(Princess, 0, CardZone.ExtraDeck);
        Assert.IsFalse(s.TrySummon(0, princess, new[] { bare, handFiend }), "An unequipped monster is not a material");
        Assert.IsFalse(s.TrySummon(0, princess, new[] { handFiend, spareFiend }), "Both materials from hand");
        Assert.IsFalse(s.TrySummon(0, princess, new[] { bare, bare }));
        Assert.IsFalse(s.TrySummon(0, princess, new[] { bare }));

        s = EquippedBoard(db, out lacrima, out requiem, out princess);
        handFiend = s.Add(Engraver, 0, CardZone.Hand);
        Assert.IsTrue(s.TrySummon(0, princess, new[] { lacrima, handFiend }), "Field host plus hand Fiend");
        Assert.AreEqual(CardZone.Graveyard, s.Zone(lacrima));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(requiem), "An equip leaves with its host");
        Assert.AreEqual(CardZone.Graveyard, s.Zone(handFiend));
        Assert.AreEqual(CardZone.Monster, s.Zone(princess));
        Assert.AreEqual(2000, s.VisibleAttack(0, princess));

        s = EquippedBoard(db, out lacrima, out requiem, out princess);
        Assert.IsTrue(s.TrySummon(0, princess, new[] { lacrima, requiem }), "An equipped Fiend in the S/T Zone is a material");
        Assert.AreEqual(CardZone.Graveyard, s.Zone(requiem));
        Assert.AreEqual(-1, s.EquippedTo(requiem));

        s = EquippedBoard(db, out lacrima, out requiem, out princess);
        int facedown = s.Add(Engraver, 0, CardZone.Monster, false);
        int extraPrincess = s.Add(Princess, 0, CardZone.ExtraDeck);
        Assert.IsFalse(s.TrySummon(0, extraPrincess, new[] { facedown, requiem }), "A face-down monster has no equip");
        Assert.IsTrue(s.TrySummon(0, extraPrincess, new[] { lacrima, facedown }), "A face-down Fiend is a material");
        Assert.AreEqual(CardZone.Graveyard, s.Zone(facedown));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(requiem));

        s = EquippedBoard(db, out lacrima, out requiem, out princess);
        int opponentFiend = s.Add(Engraver, 1, CardZone.Hand);
        Assert.IsFalse(s.TrySummon(0, princess, new[] { lacrima, opponentFiend }), "Opponent's hand is not usable");
        Assert.AreEqual(CardZone.Hand, s.Zone(opponentFiend));

        s = EquippedBoard(db, out lacrima, out requiem, out princess);
        int present = s.Add(Princess, 0, CardZone.Monster);
        handFiend = s.Add(Engraver, 0, CardZone.Hand);
        Assert.IsFalse(s.TrySummon(0, princess, new[] { lacrima, handFiend }), "Only one face-up copy per field");

        s.BeginPhase(Phase.Battle);
        Assert.IsFalse(s.TrySummon(0, princess, new[] { lacrima, requiem }), "Main Phase only");
        Assert.AreEqual(CardZone.Monster, s.Zone(lacrima));

        s = EquippedBoard(db, out lacrima, out requiem, out princess);
        handFiend = s.Add(Engraver, 0, CardZone.Hand);
        Assert.IsTrue(s.TrySummon(0, princess, new[] { lacrima, handFiend }));
        Assert.IsTrue(s.TryActivate(0, princess, 0) && s.ResolveTop(handFiend), "Its own hand material is a cost trigger");
        Assert.AreEqual(2500, s.VisibleAttack(0, princess));

        int second = s.Add(Princess, 0, CardZone.ExtraDeck);
        int desirae = s.Add(Desirae, 0, CardZone.Monster);
        var summons = new List<SummonOffer>();
        s.CollectSummons(0, summons);
        Assert.IsTrue(summons.Any(o => o.slot == second && o.materials.SequenceEqual(new[] { princess, desirae })),
            "The face-up copy is a material for the next one");
        Assert.IsTrue(summons.Where(o => o.slot == second).All(o => o.materials.Contains(princess)),
            "A copy that stays on the field blocks the summon");
        Assert.IsTrue(s.TrySummon(0, second, new[] { princess, desirae }), "An equipped Princess is a material");
        Assert.AreEqual(CardZone.Graveyard, s.Zone(princess));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(desirae));
        int screams = s.Add(Screams, 0, CardZone.BackRow, false);
        Assert.IsTrue(s.TryActivate(0, screams, 0), "A properly summoned plain Fusion is a legal choice");
        Assert.IsFalse(s.ResolveTop());
        var choices = new List<int>();
        s.CollectChoices(0, choices);
        Assert.AreEqual(new[] { desirae }, choices, "Necroquip Princess cannot be revived from the GY");
    }

    private static void CheckTriggerOnCost(CardsDB db)
    {
        int lacrima, requiem, princess;
        var s = EquippedBoard(db, out lacrima, out requiem, out princess);
        Assert.IsTrue(s.TrySummon(0, princess, new[] { lacrima, requiem }));
        Assert.IsFalse(Offers(s, 0, princess, 0), "Field materials sent as cost do not trigger");

        int maxx = s.Add(MaxxC, 0, CardZone.Hand);
        Assert.IsTrue(s.TryActivate(0, maxx, 0) && s.ResolveTop());
        Assert.IsTrue(Offers(s, 0, princess, 0), "Own hand cost offers the equip option");
        Assert.IsTrue(Offers(s, 0, princess, 1), "Own hand cost offers the draw option");
        Assert.IsTrue(s.TryActivate(0, princess, 0) && s.ResolveTop(maxx));
        Assert.AreEqual(CardZone.BackRow, s.Zone(maxx));
        Assert.AreEqual(princess, s.EquippedTo(maxx));
        Assert.AreEqual(0, s.Controller(maxx));
        Assert.AreEqual(2500, s.VisibleAttack(0, princess));
        Assert.IsFalse(Offers(s, 0, princess, 0), "Shared once per turn");
        Assert.IsFalse(Offers(s, 0, princess, 1), "Shared once per turn");

        s = EquippedBoard(db, out lacrima, out requiem, out princess);
        Assert.IsTrue(s.TrySummon(0, princess, new[] { lacrima, requiem }));
        s.Add(MaxxC, 0, CardZone.Deck);
        int before = Hand(s, 0);
        maxx = s.Add(MaxxC, 0, CardZone.Hand);
        Assert.IsTrue(s.TryActivate(0, maxx, 0) && s.ResolveTop());
        Assert.IsTrue(s.TryActivate(0, princess, 1) && s.ResolveTop());
        Assert.AreEqual(before + 1, Hand(s, 0), "Draw option draws one");
        Assert.IsFalse(Offers(s, 0, princess, 0), "Draw exhausts the shared use");

        s = EquippedBoard(db, out lacrima, out requiem, out princess);
        Assert.IsTrue(s.TrySummon(0, princess, new[] { lacrima, requiem }));
        int deckLacrima = s.Add(Lacrima, 0, CardZone.Deck);
        maxx = s.Add(MaxxC, 0, CardZone.Hand);
        int tract = s.Add(Tract, 0, CardZone.Hand);
        Assert.IsTrue(s.TryActivate(0, tract, 0) && s.ResolveTop(deckLacrima) && s.ResolveTop(maxx));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(maxx));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(tract));
        Assert.IsFalse(Offers(s, 0, princess, 0), "A monster sent from hand by effect does not trigger");
        Assert.IsFalse(Offers(s, 0, princess, 1), "A monster sent from hand by effect does not trigger");

        s = EquippedBoard(db, out lacrima, out requiem, out princess);
        Assert.IsTrue(s.TrySummon(0, princess, new[] { lacrima, requiem }));
        deckLacrima = s.Add(Lacrima, 0, CardZone.Deck);
        tract = s.Add(Tract, 0, CardZone.Hand);
        int otherTract = s.Add(Tract, 0, CardZone.Hand);
        Assert.IsTrue(s.TryActivate(0, tract, 0) && s.ResolveTop(deckLacrima) && s.ResolveTop(otherTract));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(otherTract));
        Assert.IsFalse(Offers(s, 0, princess, 0), "Only monsters trigger");
    }

    private static void CheckTriggerSources(CardsDB db)
    {
        int lacrima, requiem, princess;
        var s = EquippedBoard(db, out lacrima, out requiem, out princess);
        Assert.IsTrue(s.TrySummon(0, princess, new[] { lacrima, requiem }));
        s.BeginPhase(Phase.Main, true);
        int maxx = s.Add(MaxxC, 1, CardZone.Hand);
        Assert.IsTrue(s.TryActivate(1, maxx, 0) && s.ResolveTop());
        Assert.IsTrue(Offers(s, 0, princess, 0), "The opponent's hand cost triggers too");
        Assert.IsTrue(s.TryActivate(0, princess, 0) && s.ResolveTop(maxx));
        Assert.AreEqual(princess, s.EquippedTo(maxx));
        Assert.AreEqual(0, s.Controller(maxx), "The equip moves to the Princess controller's S/T Zone");
        Assert.AreEqual(1, s.Owner(maxx));
        Assert.AreEqual(2500, s.VisibleAttack(0, princess));
    }

    private static void CheckTriggerChoices(CardsDB db)
    {
        int lacrima, requiem, princess;
        var s = EquippedBoard(db, out lacrima, out requiem, out princess);
        Assert.IsTrue(s.TrySummon(0, princess, new[] { lacrima, requiem }));
        int maxx = s.Add(MaxxC, 0, CardZone.Hand);
        Assert.IsTrue(s.TryActivate(0, maxx, 0) && s.ResolveTop());
        Assert.IsFalse(Offers(s, 0, princess, 1), "No draw with an empty Deck");
        Assert.IsTrue(Offers(s, 0, princess, 0));
        Assert.IsTrue(s.TryActivate(0, princess, 0));
        Assert.IsFalse(s.ResolveTop());
        var choices = new List<int>();
        s.CollectChoices(0, choices);
        Assert.AreEqual(new[] { maxx }, choices, "Only the cost-sent monster is equippable");
        Assert.IsTrue(s.ResolveTop(maxx));

        s = EquippedBoard(db, out lacrima, out requiem, out princess);
        Assert.IsTrue(s.TrySummon(0, princess, new[] { lacrima, requiem }));
        for (int i = 0; i < 5; i++) s.Add(Tract, 0, CardZone.BackRow, false);
        s.Add(MaxxC, 0, CardZone.Deck);
        maxx = s.Add(MaxxC, 0, CardZone.Hand);
        Assert.IsTrue(s.TryActivate(0, maxx, 0) && s.ResolveTop());
        Assert.IsFalse(Offers(s, 0, princess, 0), "No equip option with a full S/T Zone");
        Assert.IsTrue(Offers(s, 0, princess, 1));
    }
}
