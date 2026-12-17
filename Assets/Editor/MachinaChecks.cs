using System.Collections.Generic;
using System.Linq;
using MistEra.Duels;
using NUnit.Framework;

public static class MachinaChecks
{
    private const int Citadel = 87074380, Unclaspare = 45674286, Drones = 52340444, AceToken = 52340445,
        Night = 84797028, Knight = 41739381, Cyanos = 20357457, Engraver = 60764609, Lacrima = 28803166,
        Desirae = 82135803, Requiem = 2463794, ToonWorld = 15259703, MaxxC = 23434538, Driver = 49036338,
        Princess = 93860227, UpstartGoblin = 70368879, Horn = 69932023, BlackRose = 73580471, Veiler = 97268402,
        Anaconda = 70369116, Amazon = 65475294;

    public static void Run(CardsDB db)
    {
        CheckDefinitions(db);
        CheckCitadelSweep(db);
        CheckCitadelRevival(db);
        CheckUnclaspare(db);
        CheckHornetDrones(db);
        CheckClockworkNight(db);
        CheckKnight(db);
        CheckKnightZones(db);
        CheckBlackRose(db);
        CheckUnfriendlyAmazon(db);
    }

    private static bool Offers(DuelState s, int player, int source, int index)
    {
        var offers = new List<Activation>();
        s.CollectActivations(player, offers);
        return offers.Any(o => o.source == source && o.abilityIndex == index);
    }

    private static int Slots(DuelState s, CardZone zone, int player) =>
        Enumerable.Range(0, s.Count).Count(i => s.Zone(i) == zone && s.Controller(i) == player);

    private static DuelState WithNight(CardsDB db)
    {
        var s = new DuelState(db);
        int night = s.Add(Night, 0, CardZone.Hand);
        Assert.IsTrue(s.TryActivate(0, night, 0) && s.ResolveTop());
        Assert.AreEqual(CardZone.BackRow, s.Zone(night));
        return s;
    }

    private static void CheckDefinitions(CardsDB db)
    {
        Assert.AreEqual("Machina", db.GetDefinition(Citadel).archetype);
        Assert.IsTrue(db.GetDefinition(Citadel).specialOnly);
        Assert.AreEqual(CardAttribute.DARK, db.GetDefinition(Unclaspare).attribute, "Machina Unclaspare is DARK");
        Assert.AreEqual("Continuous", db.GetDefinition(Night).race, "Clockwork Night is a Continuous Spell");
        Assert.AreEqual(8, db.GetDefinition(Knight).linkMarkers, "Clockwork Knight points Left");
        Assert.AreEqual(24501, db.GetDefinition(Citadel).eraocgId);
        Assert.AreEqual(24504, db.GetDefinition(Unclaspare).eraocgId);
        Assert.AreEqual(72441, db.GetDefinition(Night).eraocgId);
        Assert.AreEqual(52130, db.GetDefinition(Knight).eraocgId);
        Assert.AreEqual(62008, db.GetDefinition(Drones).eraocgId);
        Assert.IsTrue(db.GetDefinition(Knight).recipe.Accepts(db.GetDefinition(Cyanos)), "Machine with 500 original ATK");
        Assert.IsFalse(db.GetDefinition(Knight).recipe.Accepts(db.GetDefinition(Unclaspare)), "1800 original ATK is too high");
        Assert.IsFalse(db.GetDefinition(Knight).recipe.Accepts(db.GetDefinition(Knight)), "A Link Monster is not a material");
        Assert.IsFalse(db.GetDefinition(Knight).recipe.Accepts(db.GetDefinition(Lacrima)), "A non-Machine is not a material");
        Assert.IsFalse(db.GetDefinition(Knight).recipe.Accepts(db.GetDefinition(MaxxC)), "An Insect is not a material by itself");
        Assert.IsTrue(db.GetDefinition(AceToken).noTribute);
        CollectionAssert.Contains(db.GetDefinition(Drones).generatedCards, AceToken);
        var s = new DuelState(db);
        Assert.IsFalse(s.CanNormalSummon(0, s.Add(Citadel, 0, CardZone.Hand)), "Citadel cannot be Normal Summoned");
    }

    private static void CheckCitadelSweep(CardsDB db)
    {
        var s = new DuelState(db);
        int citadel = s.Add(Citadel, 0, CardZone.Monster);
        int own = s.Add(Unclaspare, 0, CardZone.Monster);
        int equal = s.Add(Engraver, 1, CardZone.Monster);
        int weaker = s.Add(Lacrima, 1, CardZone.Monster);
        int stronger = s.Add(Desirae, 1, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(0, citadel, 0, target: own) && s.ResolveTop());
        Assert.AreEqual(CardZone.Graveyard, s.Zone(own), "The target is destroyed");
        Assert.AreEqual(CardZone.Graveyard, s.Zone(equal), "An equal ATK opposing monster is destroyed");
        Assert.AreEqual(CardZone.Graveyard, s.Zone(weaker));
        Assert.AreEqual(CardZone.Monster, s.Zone(stronger), "A stronger opposing monster stays");
        Assert.AreEqual(CardZone.Monster, s.Zone(citadel));
        Assert.IsFalse(Offers(s, 0, citadel, 0), "Once per turn");

        s = new DuelState(db);
        citadel = s.Add(Citadel, 0, CardZone.Monster);
        own = s.Add(Unclaspare, 0, CardZone.Monster);
        stronger = s.Add(Desirae, 1, CardZone.Monster);
        Assert.IsFalse(s.TryActivate(0, citadel, 0, target: own), "Illegal without a weaker opposing monster");
        Assert.AreEqual(CardZone.Monster, s.Zone(own));
        s.BeginPhase(Phase.Main, true);
        var offers = new List<Activation>();
        s.CollectActivations(0, offers);
        Assert.IsTrue(offers.All(o => o.source != citadel || o.target == citadel),
            "Citadel itself qualifies, the 1800 ATK monster does not");

        s = new DuelState(db);
        citadel = s.Add(Citadel, 0, CardZone.Monster);
        own = s.Add(Unclaspare, 0, CardZone.Monster);
        s.Add(Engraver, 1, CardZone.Monster);
        s.BeginPhase(Phase.Main, true);
        Assert.IsTrue(Offers(s, 0, citadel, 0), "Quick Effect on the opponent's turn");

        // A face-down opposing monster is neither a reason to activate nor destroyed.
        s = new DuelState(db);
        citadel = s.Add(Citadel, 0, CardZone.Monster);
        own = s.Add(Cyanos, 0, CardZone.Monster);
        int hidden = s.Add(Lacrima, 1, CardZone.Monster, false);
        Assert.IsFalse(s.TryActivate(0, citadel, 0, target: own), "A face-down monster has no ATK to compare");
        int shown = s.Add(MaxxC, 1, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(0, citadel, 0, target: own) && s.ResolveTop());
        Assert.AreEqual(CardZone.Graveyard, s.Zone(shown));
        Assert.AreEqual(CardZone.Monster, s.Zone(hidden), "The face-down monster stays");
    }

    private static void CheckCitadelRevival(CardsDB db)
    {
        // A face-up EARTH Machine I controlled was destroyed while Citadel was in the GY.
        var s = new DuelState(db);
        int grave = s.Add(Citadel, 0, CardZone.Graveyard);
        int other = s.Add(Citadel, 0, CardZone.Graveyard);
        int citadel = s.Add(Citadel, 0, CardZone.Monster);
        int knight = s.Add(Knight, 0, CardZone.Monster);
        int maxx = s.Add(MaxxC, 1, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(0, citadel, 0, target: knight) && s.ResolveTop());
        Assert.AreEqual(CardZone.Graveyard, s.Zone(knight));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(maxx));
        Assert.IsTrue(Offers(s, 0, grave, 1), "An EARTH Machine I controlled was destroyed");
        Assert.IsTrue(Offers(s, 0, other, 1));
        Assert.IsTrue(s.TryActivate(0, grave, 1));
        Assert.IsFalse(Offers(s, 0, other, 1), "Once per turn by name");
        Assert.IsTrue(s.ResolveTop());
        Assert.AreEqual(CardZone.Monster, s.Zone(grave));

        // A LIGHT Machine does not qualify.
        s = new DuelState(db);
        grave = s.Add(Citadel, 0, CardZone.Graveyard);
        citadel = s.Add(Citadel, 0, CardZone.Monster);
        int light = s.Add(Cyanos, 0, CardZone.Monster);
        s.Add(MaxxC, 1, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(0, citadel, 0, target: light) && s.ResolveTop());
        Assert.AreEqual(CardZone.Graveyard, s.Zone(light));
        Assert.IsFalse(Offers(s, 0, grave, 1), "A LIGHT Machine does not qualify");

        // Destroying only another "Machina Citadel" does not qualify.
        s = new DuelState(db);
        grave = s.Add(Citadel, 0, CardZone.Graveyard);
        citadel = s.Add(Citadel, 0, CardZone.Monster);
        int weak = s.Add(Lacrima, 1, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(0, citadel, 0, target: citadel) && s.ResolveTop());
        Assert.AreEqual(CardZone.Graveyard, s.Zone(citadel));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(weak));
        Assert.IsFalse(Offers(s, 0, grave, 1), "A destroyed \"Machina Citadel\" does not qualify");

        // Clockwork Night: the race the monster had on the field counts, its printed race returns in the GY.
        s = WithNight(db);
        grave = s.Add(Citadel, 0, CardZone.Graveyard);
        citadel = s.Add(Citadel, 0, CardZone.Monster);
        maxx = s.Add(MaxxC, 0, CardZone.Monster);
        knight = s.Add(Knight, 0, CardZone.Monster);
        int tribute = s.Add(Unclaspare, 0, CardZone.Monster);
        weak = s.Add(Lacrima, 1, CardZone.Monster);
        Assert.AreEqual(1000, s.VisibleAttack(0, maxx), "The Insect is a Machine and gains 500");
        Assert.AreEqual(700, s.VisibleAttack(0, weak), "The opposing Machine loses 500");
        Assert.IsTrue(s.TryActivate(0, citadel, 0, target: maxx) && s.ResolveTop());
        Assert.AreEqual(CardZone.Graveyard, s.Zone(maxx));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(weak));
        Assert.IsTrue(Offers(s, 0, grave, 1), "An EARTH monster that was a Machine on the field qualifies");
        Assert.IsTrue(s.TryActivate(0, grave, 1) && s.ResolveTop());
        Assert.AreEqual(CardZone.Monster, s.Zone(grave));
        Assert.AreEqual(CardZone.Monster, s.Zone(tribute));
        Assert.IsFalse(s.TryActivate(0, knight, 1, target: maxx), "In the GY it is an Insect again");
        int machine = s.Add(Cyanos, 0, CardZone.Graveyard);
        Assert.IsTrue(s.TryActivate(0, knight, 1, target: machine), "A Machine in the GY is a legal target");
    }

    private static void CheckKnight(CardsDB db)
    {
        var s = new DuelState(db);
        int knight = s.Add(Knight, 0, CardZone.ExtraDeck);
        int cyanos = s.Add(Cyanos, 0, CardZone.Monster);
        Assert.IsTrue(s.TrySummon(0, knight, new[] { cyanos }));
        Assert.IsFalse(Offers(s, 0, knight, 0), "The search needs a face-up Continuous Spell to send");

        s = new DuelState(db);
        knight = s.Add(Knight, 0, CardZone.ExtraDeck);
        cyanos = s.Add(Cyanos, 0, CardZone.Monster);
        int toon = s.Add(ToonWorld, 0, CardZone.BackRow);
        int night = s.Add(Night, 0, CardZone.Deck);
        Assert.IsTrue(s.TrySummon(0, knight, new[] { cyanos }));
        Assert.IsTrue(Offers(s, 0, knight, 0));
        var offers = new List<Activation>();
        s.CollectActivations(0, offers);
        var search = offers.Single(o => o.source == knight && o.abilityIndex == 0);
        Assert.AreEqual(toon, search.cost, "The face-up Continuous Spell is the cost");
        Assert.AreEqual(1, offers.Count(o => o.source == knight && o.abilityIndex == 0), "Costs are enumerated once per copy");
        Assert.IsTrue(s.TryActivate(0, search), "Activation with the Continuous Spell as cost");
        Assert.AreEqual(CardZone.Graveyard, s.Zone(toon), "The Continuous Spell is sent as cost");
        Assert.IsFalse(s.ResolveTop(), "The search needs a choice");
        Assert.IsTrue(s.ResolveTop(night));
        Assert.AreEqual(CardZone.Hand, s.Zone(night));
        Assert.AreEqual(1, Slots(s, CardZone.Monster, 0), "The material left the field");

        // Knight (2): target a Machine with 1000 or less ATK in the GY; at resolution Tribute another Machine.
        int second = s.Add(Knight, 0, CardZone.Monster);
        int material = s.Add(Cyanos, 0, CardZone.Graveyard);
        int citadel = s.Add(Citadel, 0, CardZone.Graveyard);
        int unproper = s.Add(Knight, 0, CardZone.Graveyard);
        int tribute = s.Add(Unclaspare, 0, CardZone.Monster);
        Assert.IsFalse(s.TryActivate(0, second, 1, target: citadel), "3000 ATK is too high");
        Assert.IsFalse(s.TryActivate(0, second, 1, target: unproper), "A Link Monster never Link Summoned cannot be revived");
        Assert.IsTrue(s.TryActivate(0, second, 1, target: material));
        Assert.AreEqual(CardZone.Monster, s.Zone(tribute), "The Tribute is not a cost");
        Assert.IsFalse(s.ResolveTop(second), "Cannot Tribute itself");
        Assert.IsTrue(s.ResolveTop(tribute));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(tribute));
        Assert.AreEqual(CardZone.Monster, s.Zone(material));
        Assert.IsFalse(Offers(s, 0, knight, 1), "Once per turn by name");
        s.BeginPhase(Phase.Battle);
        Assert.IsFalse(s.DeclareAttack(material), "The revived monster is in Defense Position");

        // Clockwork Night itself is a face-up Continuous Spell to send.
        s = WithNight(db);
        int sent = Enumerable.Range(0, s.Count).Single(i => s.Zone(i) == CardZone.BackRow);
        int next = s.Add(Night, 0, CardZone.Deck);
        knight = s.Add(Knight, 0, CardZone.ExtraDeck);
        cyanos = s.Add(Cyanos, 0, CardZone.Monster);
        Assert.IsTrue(s.TrySummon(0, knight, new[] { cyanos }));
        Assert.IsTrue(s.TryActivate(0, knight, 0, cost: sent) && s.ResolveTop(next));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(sent));
        Assert.AreEqual(CardZone.Hand, s.Zone(next));

        // Under Clockwork Night an Insect with 500 original ATK is a Machine material.
        s = new DuelState(db);
        knight = s.Add(Knight, 0, CardZone.ExtraDeck);
        int maxx = s.Add(MaxxC, 0, CardZone.Monster);
        Assert.IsFalse(s.TrySummon(0, knight, new[] { maxx }), "An Insect is not a material");
        s = WithNight(db);
        knight = s.Add(Knight, 0, CardZone.ExtraDeck);
        maxx = s.Add(MaxxC, 0, CardZone.Monster);
        Assert.IsTrue(s.TrySummon(0, knight, new[] { maxx }), "Clockwork Night makes it a Machine");
    }

    // Knight (2) needs a Machine whose Tribute leaves a usable Main Monster Zone (GetMZoneCount(tp, c) > 0).
    private static void CheckKnightZones(CardsDB db)
    {
        var s = new DuelState(db);
        int alone = s.Add(Knight, 0, CardZone.Monster);
        int target = s.Add(Cyanos, 0, CardZone.Graveyard);
        s.Add(Engraver, 0, CardZone.Monster);
        Assert.IsFalse(s.TryActivate(0, alone, 1, target: target), "Needs another Machine to Tribute");

        s = new DuelState(db);
        int extra = s.Add(Knight, 0, CardZone.ExtraDeck);
        int cyanos = s.Add(Cyanos, 0, CardZone.Monster);
        Assert.IsTrue(s.TrySummon(0, extra, new[] { cyanos }));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(cyanos));
        var fork = s.Fork();
        int knight = s.Add(Knight, 0, CardZone.Monster);
        for (int i = 0; i < 4; i++) s.Add(Engraver, 0, CardZone.Monster);
        Assert.IsFalse(s.TryActivate(0, knight, 1, target: cyanos),
            "Tributing the Extra Monster Zone Machine does not open a Main Monster Zone");

        s = fork;
        knight = s.Add(Knight, 0, CardZone.Monster);
        for (int i = 0; i < 3; i++) s.Add(Engraver, 0, CardZone.Monster);
        int tribute = s.Add(Unclaspare, 0, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(0, knight, 1, target: cyanos), "A full board is legal when the Tribute opens a zone");
        Assert.IsFalse(s.ResolveTop(extra), "The Extra Monster Zone Machine would not open a zone");
        Assert.IsTrue(s.ResolveTop(tribute));
        Assert.AreEqual(CardZone.Monster, s.Zone(cyanos));
    }

    private static void CheckUnclaspare(CardsDB db)
    {
        // Clockwork Night searches EARTH Machines only.
        var s = new DuelState(db);
        int unclaspare = s.Add(Unclaspare, 0, CardZone.Deck);
        int citadel = s.Add(Citadel, 0, CardZone.Deck);
        int night = s.Add(Night, 0, CardZone.Graveyard);
        int discard = s.Add(ToonWorld, 0, CardZone.Hand);
        Assert.IsTrue(s.TryActivate(0, night, 1, cost: discard));
        Assert.AreEqual(CardZone.Banished, s.Zone(night));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(discard));
        Assert.IsFalse(s.ResolveTop(unclaspare), "Machina Unclaspare is DARK");
        Assert.IsTrue(s.ResolveTop(citadel));
        Assert.AreEqual(CardZone.Hand, s.Zone(citadel));

        // Returned to the hand by an effect: summon it and lock the turn to Machines.
        s = new DuelState(db);
        unclaspare = s.Add(Unclaspare, 0, CardZone.Monster);
        int horn = s.Add(Horn, 0, CardZone.BackRow, false);
        Assert.IsTrue(s.TryActivate(0, horn, 0, target: unclaspare) && s.ResolveTop(accept: false));
        Assert.AreEqual(CardZone.Hand, s.Zone(unclaspare));
        Assert.IsTrue(Offers(s, 0, unclaspare, 0), "Added to the hand except by drawing");
        Assert.IsTrue(s.TryActivate(0, unclaspare, 0) && s.ResolveTop());
        Assert.AreEqual(CardZone.Monster, s.Zone(unclaspare));
        int requiem = s.Add(Requiem, 0, CardZone.ExtraDeck);
        int fiend = s.Add(Engraver, 0, CardZone.Monster);
        Assert.IsFalse(s.TrySummon(0, requiem, new[] { fiend }), "Only Machine monsters may be Special Summoned this turn");
        Assert.AreEqual(CardZone.Monster, s.Zone(fiend));
        s.BeginPhase(Phase.Main, true);
        s.BeginPhase(Phase.Main, true);
        Assert.IsTrue(s.TrySummon(0, requiem, new[] { fiend }), "The lock ends with the turn");

        // A draw does not trigger.
        s = new DuelState(db);
        int goblin = s.Add(UpstartGoblin, 0, CardZone.Hand);
        unclaspare = s.Add(Unclaspare, 0, CardZone.Deck);
        Assert.IsTrue(s.TryActivate(0, goblin, 0) && s.ResolveTop());
        Assert.AreEqual(CardZone.Hand, s.Zone(unclaspare));
        Assert.IsFalse(Offers(s, 0, unclaspare, 0), "Drawing the card does not trigger");

        // Normal Summon: send 1 other Machina monster from the Deck.
        s = new DuelState(db);
        int hand = s.Add(Unclaspare, 0, CardZone.Hand);
        citadel = s.Add(Citadel, 0, CardZone.Deck);
        int other = s.Add(Unclaspare, 0, CardZone.Deck);
        Assert.IsTrue(s.TryNormalSummon(0, hand));
        Assert.IsFalse(Offers(s, 0, hand, 0), "A Normal Summon does not trigger the hand effect");
        Assert.IsTrue(Offers(s, 0, hand, 1));
        Assert.IsTrue(s.TryActivate(0, hand, 1));
        Assert.IsFalse(s.ResolveTop(other), "Cannot send a card with the same name");
        Assert.IsTrue(s.ResolveTop(citadel));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(citadel));
        Assert.AreEqual(CardZone.Deck, s.Zone(other));
    }

    private static void CheckHornetDrones(CardsDB db)
    {
        var s = new DuelState(db);
        int drones = s.Add(Drones, 0, CardZone.Hand);
        s.Add(Cyanos, 0, CardZone.Monster);
        Assert.IsFalse(Offers(s, 0, drones, 0), "Illegal with a monster in the Main Monster Zone");

        s = new DuelState(db);
        drones = s.Add(Drones, 0, CardZone.Hand);
        Assert.IsTrue(s.TryActivate(0, drones, 0) && s.ResolveTop());
        int token = s.Count - 1;
        Assert.AreEqual(CardZone.Graveyard, s.Zone(drones));
        Assert.AreEqual(CardZone.Monster, s.Zone(token));
        Assert.AreEqual(0, s.VisibleAttack(0, token));
        Assert.AreEqual(0, s.VisibleDefense(0, token));
        Assert.IsFalse(Offers(s, 0, drones, 0));
        int driver = s.Add(Driver, 0, CardZone.Hand);
        Assert.IsFalse(s.CanNormalSummon(0, driver), "The Token cannot be Tributed");
        s.Add(Cyanos, 0, CardZone.Monster);
        Assert.IsTrue(s.CanNormalSummon(0, driver), "Another monster can be Tributed");
        s.BeginPhase(Phase.Battle);
        Assert.IsFalse(s.DeclareAttack(token), "The Token is Special Summoned in Defense Position");

        s = new DuelState(db);
        for (int i = 0; i < 3; i++) s.Add(ToonWorld, 0, CardZone.Graveyard);
        drones = s.Add(Drones, 0, CardZone.Hand);
        Assert.IsTrue(s.TryActivate(0, drones, 0) && s.ResolveTop());
        token = s.Count - 1;
        Assert.AreEqual(1500, s.VisibleAttack(0, token));
        Assert.AreEqual(1500, s.VisibleDefense(0, token));

        // Drones itself is still on the field when the Spells are counted.
        s = new DuelState(db);
        for (int i = 0; i < 2; i++) s.Add(ToonWorld, 0, CardZone.Graveyard);
        drones = s.Add(Drones, 0, CardZone.Hand);
        Assert.IsTrue(s.TryActivate(0, drones, 0) && s.ResolveTop());
        token = s.Count - 1;
        Assert.AreEqual(0, s.VisibleAttack(0, token), "2 Spells in the GY are not enough");

        // A monster in the Extra Monster Zone does not prevent activation. Under Clockwork Night
        // the Token is a Machine but still cannot be Tributed for Clockwork Knight.
        s = WithNight(db);
        int knight = s.Add(Knight, 0, CardZone.ExtraDeck);
        int cyanos = s.Add(Cyanos, 0, CardZone.Monster);
        Assert.IsTrue(s.TrySummon(0, knight, new[] { cyanos }));
        drones = s.Add(Drones, 0, CardZone.Hand);
        Assert.IsTrue(s.TryActivate(0, drones, 0) && s.ResolveTop(), "Only the Extra Monster Zone is occupied");
        token = s.Count - 1;
        Assert.AreEqual(CardZone.Monster, s.Zone(token));
        Assert.IsFalse(s.TryActivate(0, knight, 1, target: cyanos), "The Token cannot be Tributed by an effect");
    }

    private static void CheckBlackRose(CardsDB db)
    {
        // Synchro Summon: destroy all cards on the field at once. Clockwork Night has the lower slot and is
        // moved first; Maxx "C" was still a Machine when they were destroyed together (GetPreviousRaceOnField).
        var s = WithNight(db);
        int night = Enumerable.Range(0, s.Count).Single(i => s.Zone(i) == CardZone.BackRow);
        int grave = s.Add(Citadel, 0, CardZone.Graveyard);
        int maxx = s.Add(MaxxC, 0, CardZone.Monster);
        int veiler = s.Add(Veiler, 0, CardZone.Monster);
        int engraver = s.Add(Engraver, 0, CardZone.Monster);
        int rose = s.Add(BlackRose, 0, CardZone.ExtraDeck);
        int theirs = s.Add(Lacrima, 1, CardZone.Monster);
        int theirSet = s.Add(ToonWorld, 1, CardZone.BackRow, false);
        Assert.IsTrue(s.TrySummon(0, rose, new[] { veiler, engraver }), "1 Tuner + 1 non-Tuner, Levels 1 + 6");
        Assert.IsTrue(Offers(s, 0, rose, 0), "When this card is Synchro Summoned");
        Assert.IsTrue(s.TryActivate(0, rose, 0) && s.ResolveTop());
        foreach (int card in new[] { night, maxx, rose, theirs, theirSet })
            Assert.AreEqual(CardZone.Graveyard, s.Zone(card), "All cards on the field are destroyed");
        Assert.IsTrue(Offers(s, 0, grave, 1), "Destroyed together with Clockwork Night, Maxx \"C\" was a Machine");
        Assert.IsTrue(s.TryActivate(0, grave, 1) && s.ResolveTop());
        Assert.AreEqual(CardZone.Monster, s.Zone(grave));

        // Without Clockwork Night the Insect does not qualify.
        s = new DuelState(db);
        grave = s.Add(Citadel, 0, CardZone.Graveyard);
        s.Add(MaxxC, 0, CardZone.Monster);
        veiler = s.Add(Veiler, 0, CardZone.Monster);
        engraver = s.Add(Engraver, 0, CardZone.Monster);
        rose = s.Add(BlackRose, 0, CardZone.ExtraDeck);
        Assert.IsTrue(s.TrySummon(0, rose, new[] { veiler, engraver }));
        Assert.IsTrue(s.TryActivate(0, rose, 0) && s.ResolveTop());
        Assert.IsFalse(Offers(s, 0, grave, 1), "An Insect is not a Machine");

        // Banish 1 Plant from the GY, target 1 Defense Position monster the opponent controls.
        s = new DuelState(db);
        rose = s.Add(BlackRose, 0, CardZone.Monster);
        int plant = s.Add(Anaconda, 0, CardZone.Graveyard);
        int spare = s.Add(Anaconda, 0, CardZone.Graveyard);
        int notPlant = s.Add(Cyanos, 0, CardZone.Graveyard);
        int attacker = s.Add(Engraver, 1, CardZone.Monster);
        int hidden = s.Add(Lacrima, 1, CardZone.Monster, false);
        Assert.IsFalse(s.TryActivate(0, rose, 1, cost: plant, target: attacker), "An Attack Position monster is not a target");
        Assert.IsFalse(s.TryActivate(0, rose, 1, cost: notPlant, target: hidden), "The cost is a Plant monster");
        Assert.IsTrue(s.TryActivate(0, rose, 1, cost: plant, target: hidden), "A face-down Defense Position monster is a target");
        Assert.AreEqual(CardZone.Banished, s.Zone(plant));
        Assert.IsTrue(s.ResolveTop());
        Assert.AreEqual(0, s.VisibleAttack(0, hidden), "Face-up with 0 ATK until the end of the turn");
        Assert.IsFalse(Offers(s, 0, rose, 1), "Once per turn");
        Assert.AreEqual(CardZone.Graveyard, s.Zone(spare));
        s.BeginPhase(Phase.Main, true);
        Assert.AreEqual(1200, s.VisibleAttack(1, hidden), "The ATK change ends with the turn");
        s.BeginPhase(Phase.Battle);
        Assert.IsTrue(s.DeclareAttack(hidden, rose), "It stays in face-up Attack Position");
    }

    // Maintenance cost: "Tribute 1 other monster during each of your Standby Phases, or destroy this card".
    private static void CheckUnfriendlyAmazon(CardsDB db)
    {
        // Under Clockwork Night it is an EARTH Machine; destroyed by Citadel's effect, Citadel (2) qualifies.
        var s = WithNight(db);
        int grave = s.Add(Citadel, 0, CardZone.Graveyard);
        int citadel = s.Add(Citadel, 0, CardZone.Monster);
        int amazon = s.Add(Amazon, 0, CardZone.Monster);
        s.Add(Lacrima, 1, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(0, citadel, 0, target: amazon) && s.ResolveTop());
        Assert.AreEqual(CardZone.Graveyard, s.Zone(amazon));
        Assert.IsTrue(Offers(s, 0, grave, 1), "Destroyed by a card effect while a Machine");

        // Nothing else to Tribute: destroyed as a cost, which is not "by battle or card effect".
        s = WithNight(db);
        grave = s.Add(Citadel, 0, CardZone.Graveyard);
        amazon = s.Add(Amazon, 0, CardZone.Monster);
        s.BeginPhase(Phase.Standby, true);
        Assert.AreEqual(CardZone.Monster, s.Zone(amazon), "Only during its controller's Standby Phase");
        s.BeginPhase(Phase.Standby, true);
        Assert.AreEqual(CardZone.Graveyard, s.Zone(amazon), "No other monster to Tribute");
        Assert.IsFalse(Offers(s, 0, grave, 1), "Destroyed as a cost");

        // Another monster: the controller may Tribute it instead, once per Standby Phase.
        s = new DuelState(db);
        amazon = s.Add(Amazon, 0, CardZone.Monster);
        int other = s.Add(Cyanos, 0, CardZone.Monster);
        int hidden = s.Add(Amazon, 0, CardZone.Monster, false);
        s.BeginPhase(Phase.Standby, true);
        s.BeginPhase(Phase.Standby, true);
        Assert.IsFalse(s.ResolveTop(amazon), "Cannot Tribute itself");
        Assert.IsTrue(s.ResolveTop(other));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(other));
        Assert.AreEqual(CardZone.Monster, s.Zone(amazon));
        Assert.AreEqual(CardZone.Monster, s.Zone(hidden), "A face-down copy has no maintenance");
        s.BeginPhase(Phase.Main);
        Assert.AreEqual(CardZone.Monster, s.Zone(amazon));

        // The controller may decline and let it be destroyed.
        int spare = s.Add(Cyanos, 0, CardZone.Monster);
        s.BeginPhase(Phase.Standby, true);
        s.BeginPhase(Phase.Standby, true);
        Assert.IsTrue(s.ResolveTop(accept: false));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(amazon));
        Assert.AreEqual(CardZone.Monster, s.Zone(spare));
    }

    private static void CheckClockworkNight(CardsDB db)
    {
        var s = new DuelState(db);
        int night = s.Add(Night, 0, CardZone.Hand);
        int mine = s.Add(Engraver, 0, CardZone.Monster);
        int theirs = s.Add(Engraver, 1, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(0, night, 0) && s.ResolveTop());
        Assert.AreEqual(CardZone.BackRow, s.Zone(night));
        Assert.AreEqual(2300, s.VisibleAttack(0, mine), "Own monsters gain 500 ATK");
        Assert.AreEqual(2900, s.VisibleDefense(0, mine), "Own monsters gain 500 DEF");
        Assert.AreEqual(1300, s.VisibleAttack(0, theirs), "Opposing monsters lose 500 ATK");
        Assert.AreEqual(1900, s.VisibleDefense(0, theirs), "Opposing monsters lose 500 DEF");
        Assert.IsFalse(Offers(s, 0, s.Add(Night, 0, CardZone.Hand), 0), "Only one activation per turn");
        int knight = s.Add(Knight, 0, CardZone.Monster);
        int cyanos = s.Add(Cyanos, 0, CardZone.Graveyard);
        Assert.IsTrue(s.TryActivate(0, knight, 1, target: cyanos), "A Fiend on the field is treated as a Machine");
        Assert.IsTrue(s.ResolveTop(mine));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(mine));
        Assert.AreEqual(CardZone.Monster, s.Zone(cyanos));
    }
}
