using System.Collections.Generic;
using MistEra.Duels;
using NUnit.Framework;

// Replay observed decisions. No card identities or combo priorities are supplied to the planner.
public static class LiveTwinChecks
{
    private const int Ki = 36326160, Lil = 73810864, Deal = 6636319, Requiem = 2463794,
        Crimson = 28803166, Paradise = 99989863, Desirae = 82135803, EvilLil = 36609519,
        EvilKi = 9205574, Ash = 14558128, Frost = 54257392, Sunny = 93672138;

    private sealed class Fixture
    {
        public readonly DuelState game;
        private readonly Dictionary<int, int> first = new Dictionary<int, int>();
        public int this[int id] => first[id];
        public Fixture(CardsDB db, int opener)
        {
            game = new DuelState(db);
            int extra = 0;
            foreach (var card in db.data)
                for (int i = 0; i < card.copies; i++)
                {
                    var zone = card.recipe != null ? CardZone.ExtraDeck :
                        (card.id == opener && i == 0 ? CardZone.Hand : CardZone.Deck);
                    int slot = game.Add(card.id, 0, zone);
                    if (zone == CardZone.ExtraDeck) extra++;
                    if (i == 0) first.Add(card.id, slot);
                }
            Assert.AreEqual(35, first.Count);
            Assert.AreEqual(55, game.Count);
            Assert.AreEqual(15, extra);
        }
    }

    private static List<Activation> Offers(DuelState state, int source, int index)
    {
        var result = new List<Activation>();
        state.CollectActivations(state.Controller(source), result);
        result.RemoveAll(x => x.source != source || x.abilityIndex != index);
        return result;
    }

    private static void Choose(DuelState game, int count, int slot)
    {
        Assert.IsFalse(game.ResolveTop());
        Assert.IsTrue(game.PendingChoice);
        var choices = new List<int>();
        game.CollectChoices(game.ChoosingPlayer, choices);
        Assert.AreEqual(count, choices.Count, "Choice for slot " + slot);
        CollectionAssert.Contains(choices, slot);
        Assert.IsTrue(game.ResolveTop(slot));
    }

    public static void Run(CardsDB db)
    {
        var deck = new DuelState(db);
        deck.AddDeck(0, 137);
        Assert.AreEqual(55, deck.Count);
        for (int i = 0; i < deck.Count; i++) Assert.AreEqual(0, deck.VisibleId(1, i));
        var opening = new DuelState(db);
        opening.AddDeck(0, 137, 5);
        opening.AddDeck(1, 191, 5);
        int mine = 0, theirs = 0;
        for (int i = 0; i < opening.Count; i++)
        {
            if (opening.Zone(i) != CardZone.Hand) continue;
            if (opening.Controller(i) == 0) mine++; else theirs++;
            Assert.AreEqual(0, opening.VisibleId(1 - opening.Controller(i), i));
        }
        Assert.AreEqual(5, mine);
        Assert.AreEqual(5, theirs);
        foreach (int interrupt in new[] { 0, 1, 2 }) Replay(db, interrupt);
        Extended(db);
        Search(db);
        Fiend(db);
        Restrictions(db);
        Responses(db);
        Unchained(db);
        Fusions(db);
        Movement(db);
    }

    private static void Replay(CardsDB db, int interrupt)
    {
        var f = new Fixture(db, Ki);
        var game = f.game;
        int other = game.Add(Ki, 1, CardZone.Hand);
        int frost = game.Add(Frost, 1, CardZone.Hand);
        int partner = game.Add(Lil, 1, CardZone.Deck);
        int ash = interrupt == 0 ? -1 : game.Add(Ash, 1, CardZone.Hand);
        Assert.IsTrue(game.TryNormalSummon(0, f[Ki]));
        Assert.IsTrue(game.TryActivate(0, f[Ki], 0));
        if (interrupt == 1)
        {
            Assert.IsTrue(game.TryActivate(1, ash, 0, ash));
            Assert.IsTrue(game.ResolveTop());
            Assert.IsTrue(game.ResolveTop());
            Assert.AreEqual(CardZone.Deck, game.Zone(f[Lil]));
        }
        else Choose(game, 4, f[Lil]);

        var materials = new List<int>();
        game.CollectMaterials(0, f[Deal], materials);
        CollectionAssert.AreEqual(new[] { f[Ki] }, materials);
        Assert.IsTrue(game.TrySummon(0, f[Deal], materials));
        var payments = Offers(game, f[Deal], 0);
        Assert.AreEqual(interrupt == 1 ? 5 : 4, payments.Count);
        Assert.IsTrue(payments.Exists(x => x.costId == 82699999));
        Assert.IsTrue(payments.Exists(x => x.costId == EvilLil));
        Assert.IsTrue(game.TryActivate(0, f[Deal], 0, f[EvilLil]));
        Assert.IsTrue(game.ResolveTop());
        game.CollectMaterials(0, f[Requiem], materials);
        CollectionAssert.AreEqual(new[] { f[Deal] }, materials);
        Assert.IsTrue(game.TrySummon(0, f[Requiem], materials));
        game.BeginPhase(Phase.End);
        game.BeginPhase(Phase.Main, true);
        Assert.IsTrue(game.TryNormalSummon(1, other));
        Assert.IsTrue(game.TryActivate(1, other, 0));
        Assert.IsTrue(game.TryActivate(0, f[Requiem], 0, f[Requiem]));
        Assert.AreEqual(CardZone.Graveyard, game.Zone(f[Requiem]));
        if (interrupt == 2)
        {
            Assert.IsTrue(game.TryActivate(1, ash, 0, ash));
            Assert.IsTrue(game.ResolveTop());
            Assert.IsTrue(game.ResolveTop());
            Assert.IsTrue(game.ResolveTop(partner));
            Assert.AreEqual(CardZone.Deck, game.Zone(f[Crimson]));
            Assert.AreEqual(CardZone.Graveyard, game.Zone(f[Requiem]));
            Assert.IsEmpty(Offers(game, f[Paradise], 1));
            return;
        }
        Choose(game, 4, f[Crimson]);
        Assert.IsTrue(game.ResolveTop(partner));
        Assert.IsTrue(game.TryActivate(0, f[Crimson], 0));
        Choose(game, 7, f[Paradise]);
        Assert.IsEmpty(Offers(game, f[Paradise], 1));
        Assert.IsTrue(game.TryActivate(1, frost, 0));
        Assert.AreEqual(0, game.ChainCount);
        Assert.IsTrue(game.TryActivate(0, f[Paradise], 1, f[Paradise]));
        Assert.AreEqual(CardZone.Banished, game.Zone(f[Paradise]));
        Choose(game, 7, f[Desirae]);
        var offers = Offers(game, f[Desirae], 1);
        Assert.AreEqual(interrupt == 1 ? 8 : 10, offers.Count);
        Assert.IsTrue(offers.Exists(x => x.cost == f[Deal] && x.target == other));
        Assert.IsTrue(game.TryActivate(0, f[Desirae], 1, f[Requiem], other));
        Assert.AreEqual(CardZone.ExtraDeck, game.Zone(f[Requiem]));
        Assert.IsTrue(game.ResolveTop());
        Assert.AreEqual(CardZone.Graveyard, game.Zone(other));
        Assert.AreEqual(CardZone.Monster, game.Zone(f[Crimson]));
        Assert.AreEqual(CardZone.Monster, game.Zone(frost));
    }

    private static void Extended(CardsDB db)
    {
        var f = new Fixture(db, Ki);
        var g = f.game;
        Assert.IsTrue(g.TryNormalSummon(0, f[Ki]));
        Assert.IsTrue(g.TryActivate(0, f[Ki], 0));
        Assert.IsTrue(g.ResolveTop(f[Lil]));
        Assert.IsTrue(g.TrySummon(0, f[EvilKi], new[] { f[Ki], f[Lil] }));
        Assert.IsTrue(g.TryActivate(0, f[EvilKi], 1));
        Choose(g, 1, f[Lil]);
        Assert.IsFalse(g.TrySummon(0, f[29301450], new[] { f[EvilKi], f[Lil] }));
        Assert.IsTrue(g.TrySummon(0, f[EvilLil], new[] { f[EvilKi], f[Lil] }));
        Assert.IsTrue(g.TryActivate(0, f[EvilLil], 1));
        Choose(g, 2, f[EvilKi]);
        Assert.IsTrue(g.TryActivate(0, f[EvilKi], 0));
        Assert.IsTrue(g.ResolveTop());
        int hand = 0;
        for (int i = 0; i < g.Count; i++) if (g.Zone(i) == CardZone.Hand) hand++;
        Assert.AreEqual(1, hand);
        var offers = new List<SummonOffer>();
        g.CollectSummons(0, offers);
        Assert.AreEqual(2, offers.FindAll(s => !s.normal && g.VisibleId(0, s.slot) == Sunny).Count);
        Assert.IsFalse(offers.Exists(s => s.slot == f[29301450]));
        var split = g.Fork();
        Assert.IsTrue(split.TrySummon(0, f[Sunny], new[] { f[EvilKi], f[EvilLil] }));
        Assert.IsTrue(split.TryActivate(0, f[Sunny], 0, f[Sunny]));
        Assert.IsFalse(split.ResolveTop(f[EvilKi]));
        Assert.IsTrue(split.ResolveTop(f[EvilLil]));
        Assert.AreEqual(CardZone.Monster, split.Zone(f[EvilKi]));
        Assert.AreEqual(CardZone.Monster, split.Zone(f[EvilLil]));
        Assert.IsTrue(g.TrySummon(0, f[Deal], new[] { f[EvilKi] }));
        Assert.AreEqual(1, g.MonsterPosition(f[Deal]));
        Assert.IsTrue(g.TrySummon(0, f[Requiem], new[] { f[Deal] }));
        Assert.AreEqual(CardZone.Monster, g.Zone(f[EvilLil]));
    }

    private static void Search(CardsDB db)
    {
        var f = new Fixture(db, 61976639);
        var g = f.game;
        Assert.IsTrue(g.TryActivate(0, f[61976639], 0));
        Assert.IsFalse(g.ResolveTop());
        Assert.AreEqual(37582948, g.ChoiceId(0, f[37582948]));
        Assert.AreEqual(0, g.ChoiceId(1, f[37582948]));
        Assert.AreEqual(0, g.ChoiceId(0, f[Ki]));
        Choose(g, 4, f[37582948]);
        Assert.AreEqual(0, g.ChoiceId(0, f[37582948]));
        Assert.AreEqual(CardZone.Graveyard, g.Zone(f[61976639]));
        Assert.IsTrue(g.TryActivate(0, f[37582948], 0));
        Choose(g, 9, f[Ki]);
        Assert.AreEqual(CardZone.BackRow, g.Zone(f[37582948]));
        Assert.IsTrue(g.TryNormalSummon(0, f[Ki]));
        Assert.IsTrue(g.TryActivate(0, f[Ki], 0));
        Choose(g, 4, f[Lil]);
        f = new Fixture(db, Lil);
        Assert.IsTrue(f.game.TryNormalSummon(0, f[Lil]));
        Assert.IsTrue(f.game.TryActivate(0, f[Lil], 0));
        Choose(f.game, 5, f[Frost]);
    }

    private static void Fiend(CardsDB db)
    {
        var f = new Fixture(db, 60764609);
        var g = f.game;
        int engraver = f[60764609], tract = f[98567237], lurrie = f[97651498];
        Assert.IsTrue(g.TryActivate(0, engraver, 0, engraver));
        Choose(g, 4, tract);
        Assert.IsTrue(g.TryActivate(0, tract, 0));
        Assert.IsFalse(g.ResolveTop(lurrie));
        Assert.IsTrue(g.ResolveTop(lurrie));
        Assert.IsTrue(g.TryActivate(0, lurrie, 0));
        Assert.IsTrue(g.ResolveTop());
        Assert.IsTrue(g.TrySummon(0, f[Requiem], new[] { lurrie }));
        Assert.IsTrue(g.TryActivate(0, engraver, 2, lurrie));
        Assert.IsTrue(g.ResolveTop());
        Assert.AreEqual(CardZone.Monster, g.Zone(engraver));
    }

    private static void Restrictions(CardsDB db)
    {
        var g = new DuelState(db);
        int sweet = g.Add(82699999, 0, CardZone.Graveyard);
        int ki = g.Add(Ki, 0, CardZone.Monster);
        int knight = g.Add(29301450, 0, CardZone.ExtraDeck);
        int evil = g.Add(EvilLil, 0, CardZone.ExtraDeck);
        Assert.IsTrue(g.TryActivate(0, sweet, 1));
        Assert.IsTrue(g.ResolveTop());
        g.BeginPhase(Phase.Main, true);
        g.BeginPhase(Phase.Main, true);
        Assert.IsFalse(g.TrySummon(0, knight, new[] { sweet, ki }));
        Assert.IsTrue(g.TrySummon(0, evil, new[] { sweet, ki }));
        int other = g.Add(Frost, 0, CardZone.Monster);
        Assert.IsTrue(g.TrySummon(0, knight, new[] { evil, other }));

        g = new DuelState(db);
        ki = g.Add(Ki, 0, CardZone.Monster);
        int deal = g.Add(Deal, 0, CardZone.ExtraDeck);
        int material = g.Add(60764609, 0, CardZone.Monster);
        int requiem = g.Add(Requiem, 0, CardZone.ExtraDeck);
        Assert.IsTrue(g.TrySummon(0, deal, new[] { ki }));
        Assert.IsFalse(g.TrySummon(0, requiem, new[] { material }));
        var full = g.Fork();
        for (int i = 0; i < 4; i++) full.Add(Lil, 0, CardZone.Monster);
        int high = full.Add(60764609, 0, CardZone.Hand);
        var options = new List<SummonOffer>();
        full.CollectSummons(0, options);
        Assert.IsFalse(options.Exists(x => x.slot == high && x.materials[0] == deal));
        Assert.IsFalse(full.TryNormalSummon(0, high, new[] { deal }));
        Assert.AreEqual(CardZone.Monster, full.Zone(deal));
        Assert.IsTrue(full.TryNormalSummon(0, high, new[] { material }));
        Assert.AreEqual(CardZone.Monster, g.Zone(material));
        Assert.IsTrue(g.TrySummon(0, requiem, new[] { deal }));
        Assert.IsTrue(g.TryActivate(0, requiem, 1, target: material));
        Assert.IsTrue(g.ResolveTop());
        Assert.AreEqual(2400, g.VisibleAttack(0, material));
    }

    private static void Responses(CardsDB db)
    {
        var g = new DuelState(db);
        int a = g.Add(60764609, 0, CardZone.Monster);
        int b = g.Add(41165831, 0, CardZone.Monster);
        int king = g.Add(79559912, 0, CardZone.ExtraDeck);
        int first = g.Add(Requiem, 1, CardZone.Monster);
        int second = g.Add(EvilKi, 1, CardZone.Monster);
        g.Add(Crimson, 1, CardZone.Deck);
        g.Add(Lil, 1, CardZone.Graveyard);
        Assert.IsTrue(g.TrySummon(0, king, new[] { a, b }));
        Assert.IsTrue(g.TryActivate(1, first, 0, first));
        Assert.IsTrue(g.TryActivate(0, king, 0, a));
        Assert.IsTrue(g.TryActivate(1, second, 1));
        Assert.IsTrue(g.TryActivate(0, king, 0, b));
        Assert.AreEqual(CardZone.Graveyard, g.Zone(a));
        Assert.AreEqual(CardZone.Graveyard, g.Zone(b));
        for (int i = 0; i < 4; i++) Assert.IsTrue(g.ResolveTop());
        Assert.AreEqual(CardZone.Graveyard, g.Zone(second));

        g = new DuelState(db);
        int ki = g.Add(Ki, 0, CardZone.Hand);
        int sweet = g.Add(82699999, 0, CardZone.Hand);
        int lil = g.Add(Lil, 0, CardZone.Deck);
        int ash = g.Add(Ash, 1, CardZone.Hand);
        Assert.IsTrue(g.TryNormalSummon(0, ki));
        Assert.IsTrue(g.TryActivate(0, ki, 0));
        Assert.IsTrue(g.TryActivate(1, ash, 0, ash));
        Assert.IsTrue(g.TryActivate(0, sweet, 0, sweet));
        Assert.IsTrue(g.ResolveTop());
        Assert.IsTrue(g.ResolveTop());
        Assert.IsTrue(g.ResolveTop(lil));
    }

    private static void Unchained(CardsDB db)
    {
        var g = new DuelState(db);
        int chamber = g.Add(80801743, 0, CardZone.Hand);
        int shar = g.Add(41165831, 0, CardZone.Hand);
        int extra = g.Add(41165831, 0, CardZone.Deck);
        int yama = g.Add(24269961, 0, CardZone.ExtraDeck);
        var equipped = g.Fork();
        int spell = equipped.Add(49867899, 0, CardZone.BackRow);
        Assert.IsFalse(equipped.TryActivate(0, shar, 0, target: spell));
        Assert.IsTrue(g.TrySet(0, chamber));
        Assert.IsFalse(g.TryActivate(0, chamber, 0));
        Assert.IsTrue(g.TryActivate(0, shar, 0, target: chamber));
        Assert.IsTrue(g.ResolveTop());
        Assert.IsTrue(g.TryActivate(0, chamber, 1));
        Assert.IsTrue(g.ResolveTop(extra));
        Assert.IsTrue(g.TrySummon(0, yama, new[] { shar, extra }));
        Assert.IsTrue(g.TryActivate(0, yama, 0));
        Choose(g, 2, shar);
        int rage = g.Add(67680512, 0, CardZone.ExtraDeck);
        int fiend = g.Add(Crimson, 0, CardZone.Monster);
        int knight = g.Add(29301450, 0, CardZone.ExtraDeck);
        Assert.IsTrue(g.TrySummon(0, rage, new[] { yama, fiend }));
        g.BeginPhase(Phase.Main, true);
        g.Add(Ki, 1, CardZone.Monster);
        int treat = g.Add(81078880, 1, CardZone.Hand);
        Assert.IsTrue(g.TryActivate(1, treat, 0));
        Assert.IsTrue(g.TryActivate(0, rage, 0, target: treat));
        Assert.IsTrue(g.ResolveTop(knight));
        Assert.AreEqual(CardZone.Graveyard, g.Zone(treat));
        Assert.AreEqual(1, g.Owner(treat));
    }

    private static void Fusions(CardsDB db)
    {
        var g = new DuelState(db);
        int sequence = g.Add(49867899, 0, CardZone.Monster);
        int result = g.Add(Desirae, 0, CardZone.ExtraDeck);
        int a = g.Add(60764609, 0, CardZone.Graveyard);
        int b = g.Add(Deal, 0, CardZone.Graveyard);
        int c = g.Add(Requiem, 0, CardZone.Graveyard);
        Assert.IsTrue(g.TryActivate(0, sequence, 0));
        Assert.IsFalse(g.ResolveTop());
        var offers = new List<SummonOffer>();
        g.CollectSummons(0, offers);
        Assert.AreEqual(1, offers.Count);
        Assert.IsTrue(g.ResolveTop(result, materials: offers[0].materials));
        Assert.AreEqual(CardZone.Deck, g.Zone(a));
        Assert.AreEqual(CardZone.ExtraDeck, g.Zone(b));
        Assert.AreEqual(CardZone.ExtraDeck, g.Zone(c));
        Assert.AreEqual(CardZone.Monster, g.Zone(result));

        g = new DuelState(db);
        int tract = g.Add(98567237, 0, CardZone.Graveyard);
        result = g.Add(46640168, 0, CardZone.ExtraDeck);
        a = g.Add(60764609, 0, CardZone.Hand);
        b = g.Add(Crimson, 0, CardZone.Monster);
        Assert.IsTrue(g.TryActivate(0, tract, 1, tract));
        Assert.IsTrue(g.ResolveTop(result, materials: new[] { a, b }));
        Assert.IsTrue(g.TryActivate(0, result, 1, target: b));
        Assert.IsTrue(g.ResolveTop());
        Assert.AreEqual(CardZone.Monster, g.Zone(b));
    }

    private static void Movement(CardsDB db)
    {
        var g = new DuelState(db);
        int channel = g.Add(35487920, 1, CardZone.BackRow);
        int lil = g.Add(Lil, 1, CardZone.Monster);
        int attacker = g.Add(EvilKi, 0, CardZone.Monster);
        g.BeginPhase(Phase.Battle);
        Assert.IsTrue(g.DeclareAttack(attacker, lil));
        Assert.IsTrue(g.TryActivate(1, channel, 1, lil));
        Assert.IsTrue(g.ResolveTop());
        Assert.IsFalse(g.ApplyBattleDamage(1, 600));
        g.BeginPhase(Phase.End);
        Assert.IsTrue(g.TryActivate(1, channel, 3, target: lil));
        Assert.IsTrue(g.ResolveTop());
        Assert.AreEqual(CardZone.Hand, g.Zone(lil));

        g = new DuelState(db);
        int frost = g.Add(Frost, 1, CardZone.Graveyard);
        g.Add(EvilLil, 1, CardZone.Monster);
        int top = g.Add(Ki, 1, CardZone.Deck);
        int password = g.Add(61976639, 0, CardZone.Hand);
        int snitch = g.Add(37582948, 0, CardZone.Deck);
        Assert.IsTrue(g.TryActivate(0, password, 0));
        Assert.IsTrue(g.ResolveTop(snitch));
        Assert.IsTrue(g.TryActivate(1, frost, 1, frost));
        Assert.IsTrue(g.ResolveTop());
        Assert.AreEqual(CardZone.Hand, g.Zone(top));
    }
}
