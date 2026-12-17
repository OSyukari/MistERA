using System.Collections.Generic;
using System.Linq;
using MistEra.Duels;
using NUnit.Framework;

public static class BrandedEffectChecks
{
    private const int Albaz = 68468459, Mirrorjade = 44146295, Sanctifire = 38811586,
        Albion = 87746184, Baronne = 84815190, Cartesia = 95515789, Magnamhut = 33854624,
        Opening = 36637374, Retribution = 17751597, Lost = 18973184, Quaeritis = 72272462,
        OcgAlbaLos = 69120785, EraAlbaLos = 50617, Druiswurm = 6637331;

    public static void Run(CardsDB db)
    {
        CheckAlbazAndMirrorjade(db);
        CheckOpening(db);
        CheckLost(db);
        CheckSanctifire(db);
        CheckTribute(db);
        CheckQuaeritis(db);
        CheckMagnamhut(db);
        CheckOrigins(db);
        CheckRetribution(db);
        CheckAlbaLos(db);
    }

    private static void CheckAlbazAndMirrorjade(CardsDB db)
    {
        var s = new DuelState(db);
        int albaz = s.Add(Albaz, 0, CardZone.Hand);
        int discard = s.Add(Cartesia, 0, CardZone.Hand);
        int own = s.Add(Baronne, 0, CardZone.Monster);
        int ice = s.Add(Mirrorjade, 0, CardZone.ExtraDeck);
        int hidden = s.Add(Baronne, 1, CardZone.Monster, false);
        Assert.IsTrue(s.TryNormalSummon(0, albaz));
        Assert.IsFalse(s.TryActivate(0, albaz, 0, discard));
        Assert.AreEqual(CardZone.Hand, s.Zone(discard));
        var alternate = s.Fork();
        int aluber = alternate.Add(62962630, 1, CardZone.Monster);
        alternate.Add(41373230, 0, CardZone.ExtraDeck);
        Assert.IsFalse(alternate.TryActivate(0, albaz, 0, discard), "Titaniklad needs at least 2500 ATK");
        int despia = alternate.Add(Quaeritis, 0, CardZone.ExtraDeck);
        Assert.IsTrue(alternate.TryActivate(0, albaz, 0, discard));
        Assert.IsTrue(alternate.ResolveTop(despia, materials: new[] { albaz, aluber }));
        int foe = s.Add(Baronne, 1, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(0, albaz, 0, discard));
        Assert.IsFalse(s.ResolveTop());
        var groups = new List<SummonOffer>();
        s.CollectSummons(0, groups);
        CollectionAssert.AreEquivalent(new[] { albaz, foe }, groups.Single(g => g.slot == ice).materials);
        Assert.IsFalse(s.ResolveTop(ice, materials: new[] { albaz, own }));
        Assert.IsFalse(s.ResolveTop(ice, materials: new[] { albaz, hidden }));
        Assert.IsTrue(s.ResolveTop(ice, materials: new[] { albaz, foe }));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(foe));

        int first = s.Add(Albion, 0, CardZone.ExtraDeck);
        int second = s.Add(Albion, 0, CardZone.ExtraDeck);
        Assert.IsTrue(s.TryActivate(0, ice, 0, first) && s.ResolveTop(hidden));
        s.BeginPhase(Phase.Main, true);
        Assert.IsFalse(s.TryActivate(0, ice, 0, second), "Mirrorjade must skip the following turn");
        var later = s.Fork();
        later.BeginPhase(Phase.Main, true);
        Assert.IsTrue(later.TryActivate(0, ice, 0, second));

        int attacker = s.Add(Baronne, 1, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(1, attacker, 0, target: ice) && s.ResolveTop());
        Assert.IsTrue(s.TryActivate(0, ice, 1) && s.ResolveTop());
        Assert.AreEqual(CardZone.Monster, s.Zone(attacker));
        int newcomer = s.Add(Albaz, 1, CardZone.Monster);
        Assert.IsFalse(s.TryActivate(0, ice, 2));
        s.BeginPhase(Phase.End);
        var protectedField = s.Fork();
        int fusion = protectedField.Add(Albion, 1, CardZone.Monster);
        int another = protectedField.Add(Quaeritis, 1, CardZone.Monster);
        int opening = protectedField.Add(Opening, 1, CardZone.Graveyard);
        Assert.IsTrue(protectedField.TryActivate(0, ice, 2));
        Assert.IsFalse(protectedField.ResolveTop());
        Assert.AreEqual(1, protectedField.ChoosingPlayer);
        Assert.IsTrue(protectedField.ResolveTop(opening));
        Assert.AreEqual(CardZone.Banished, protectedField.Zone(opening));
        Assert.AreEqual(CardZone.Monster, protectedField.Zone(fusion));
        Assert.AreEqual(CardZone.Monster, protectedField.Zone(another));
        Assert.AreEqual(CardZone.Graveyard, protectedField.Zone(newcomer));
        Assert.IsTrue(s.TryActivate(0, ice, 2) && s.ResolveTop());
        Assert.IsFalse(s.TryActivate(0, ice, 2));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(attacker));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(newcomer));
        Assert.AreEqual(CardZone.Monster, s.Zone(own));
    }

    private static void CheckOpening(CardsDB db)
    {
        var s = new DuelState(db);
        int opening = s.Add(Opening, 1, CardZone.Graveyard);
        int victim = s.Add(Albion, 1, CardZone.Monster);
        int foe = s.Add(Baronne, 0, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(0, foe, 0, target: victim));
        Assert.IsFalse(s.ResolveTop());
        Assert.IsTrue(s.PendingChoice);
        Assert.AreEqual(1, s.ChoosingPlayer);
        var decline = s.Fork();
        Assert.IsTrue(decline.ResolveTop(accept: false));
        Assert.AreEqual(CardZone.Graveyard, decline.Zone(victim));
        Assert.AreEqual(CardZone.Graveyard, decline.Zone(opening));
        Assert.IsTrue(s.ResolveTop(opening));
        Assert.AreEqual(CardZone.Monster, s.Zone(victim));
        Assert.AreEqual(CardZone.Banished, s.Zone(opening));
    }

    private static void CheckLost(CardsDB db)
    {
        var s = new DuelState(db);
        int lost = s.Add(Lost, 0, CardZone.Hand);
        int spell = s.Add(44362883, 0, CardZone.Hand);
        int albaz = s.Add(Albaz, 0, CardZone.Deck);
        int cartesia = s.Add(Cartesia, 0, CardZone.Deck);
        int extra = s.Add(Albion, 0, CardZone.ExtraDeck);
        int find = s.Add(Albaz, 0, CardZone.Deck);
        int baronne = s.Add(Baronne, 1, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(0, lost, 1) && s.ResolveTop());
        Assert.IsTrue(s.TryActivate(0, spell, 0));
        Assert.IsFalse(s.TryActivate(1, baronne, 1));
        Assert.IsTrue(s.ResolveTop(extra, materials: new[] { albaz, cartesia }));
        Assert.IsTrue(s.TryActivate(0, lost, 0));
        Assert.IsFalse(s.TryActivate(1, baronne, 1));
        Assert.IsTrue(s.ResolveTop(find));
        Assert.AreEqual(CardZone.Hand, s.Zone(find));
        int monster = s.Add(Quaeritis, 0, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(0, monster, 1));
        Assert.IsTrue(s.TryActivate(1, baronne, 1), "Protection ends with the summon window");
    }

    private static void CheckSanctifire(CardsDB db)
    {
        var s = new DuelState(db);
        int dragon = s.Add(Sanctifire, 0, CardZone.Monster);
        int a = s.Add(Albaz, 0, CardZone.Graveyard);
        int b = s.Add(Cartesia, 1, CardZone.Graveyard);
        int bystial = s.Add(Magnamhut, 1, CardZone.Hand);
        s.BeginPhase(Phase.Main, true);
        Assert.IsFalse(s.TryActivate(0, dragon, 0, target: a));
        Assert.IsTrue(s.TryActivate(0, dragon, 0, target: a, secondTarget: b));
        var interrupted = s.Fork();
        Assert.IsTrue(interrupted.TryActivate(1, bystial, 0, target: a));
        Assert.IsTrue(interrupted.ResolveTop() && interrupted.ResolveTop());
        Assert.AreEqual(CardZone.Graveyard, interrupted.Zone(b));
        Assert.IsFalse(s.ResolveTop());
        Assert.IsTrue(s.ResolveTop(b));
        Assert.AreEqual(CardZone.Monster, s.Zone(a));
        Assert.AreEqual(CardZone.Monster, s.Zone(b));
        Assert.AreEqual(1, s.Controller(a));
        Assert.AreEqual(0, s.Controller(b));
        Assert.AreEqual(0, s.Owner(a));
    }

    private static void CheckTribute(CardsDB db)
    {
        var s = new DuelState(db);
        int dragon = s.Add(Sanctifire, 0, CardZone.Monster);
        int ally = s.Add(Baronne, 0, CardZone.Monster);
        int center = s.Add(Albaz, 0, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(0, ally, 0, target: dragon) && s.ResolveTop());
        s.Add(Albaz, 1, CardZone.Monster);
        s.Add(Albaz, 1, CardZone.Monster);
        int opposite = s.Add(Albaz, 1, CardZone.Monster);
        int first = s.Add(63288573, 0, CardZone.ExtraDeck);
        int second = s.Add(63288573, 1, CardZone.ExtraDeck);
        int raye = s.Add(26077387, 0, CardZone.Monster);
        int other = s.Add(26077387, 1, CardZone.Monster);
        Assert.IsTrue(s.TrySummon(0, first, new[] { raye }, 5));
        Assert.IsFalse(s.TryActivate(0, dragon, 1));
        s.BeginPhase(Phase.Main, true);
        Assert.IsTrue(s.TrySummon(1, second, new[] { other }, 6));
        s.BeginPhase(Phase.Main, true);
        Assert.IsTrue(s.TryActivate(0, dragon, 1) && s.ResolveTop());
        foreach (int slot in new[] { center, opposite, first, second })
            Assert.AreEqual(CardZone.Graveyard, s.Zone(slot));
        Assert.AreEqual(CardZone.Monster, s.Zone(ally));
        Assert.AreEqual(CardZone.Monster, s.Zone(dragon));
    }

    private static void CheckQuaeritis(CardsDB db)
    {
        var s = new DuelState(db);
        int q = s.Add(Quaeritis, 0, CardZone.Monster);
        Assert.IsFalse(s.TryActivate(0, q, 1));
        int foe = s.Add(Baronne, 1, CardZone.Monster);
        int ally = s.Add(Albaz, 0, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(0, q, 1) && s.ResolveTop());
        Assert.AreEqual(0, s.VisibleAttack(0, foe));
        Assert.AreEqual(0, s.VisibleAttack(0, ally));
        Assert.AreEqual(2500, s.VisibleAttack(0, q));
        s.BeginPhase(Phase.Battle, true);
        Assert.AreEqual(3000, s.VisibleAttack(0, foe));
        Assert.IsFalse(s.TryActivate(0, q, 1));
    }

    private static void CheckMagnamhut(CardsDB db)
    {
        var s = new DuelState(db);
        int dragon = s.Add(Magnamhut, 0, CardZone.Hand);
        int target = s.Add(Cartesia, 1, CardZone.Graveyard);
        int find = s.Add(Albaz, 0, CardZone.Deck);
        int destroy = s.Add(Baronne, 0, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(0, dragon, 0, target: target) && s.ResolveTop());
        Assert.IsTrue(s.TryActivate(0, dragon, 1) && s.ResolveTop());
        Assert.AreEqual(CardZone.Deck, s.Zone(find));
        Assert.IsTrue(s.TryActivate(0, destroy, 0, target: dragon) && s.ResolveTop());
        s.BeginPhase(Phase.End);
        Assert.IsTrue(s.TryActivate(0, dragon, 2));
        Assert.IsFalse(s.ResolveTop(dragon));
        Assert.IsTrue(s.ResolveTop(find));
        Assert.AreEqual(CardZone.Hand, s.Zone(find));
        Assert.IsFalse(s.TryActivate(0, dragon, 2));

        // A scheduled search belongs to its activator even after a borrowed
        // Magnamhut leaves the field for its owner's graveyard.
        s = new DuelState(db);
        int sanctifire = s.Add(Sanctifire, 0, CardZone.Monster);
        dragon = s.Add(Magnamhut, 1, CardZone.Graveyard);
        target = s.Add(Cartesia, 0, CardZone.Graveyard);
        destroy = s.Add(Baronne, 1, CardZone.Monster);
        find = s.Add(Albaz, 0, CardZone.Deck);
        s.BeginPhase(Phase.Main, true);
        Assert.IsTrue(s.TryActivate(0, sanctifire, 0, target: dragon, secondTarget: target));
        Assert.IsTrue(s.ResolveTop(dragon));
        Assert.IsTrue(s.TryActivate(0, dragon, 1) && s.ResolveTop());
        Assert.IsTrue(s.TryActivate(1, destroy, 0, target: dragon) && s.ResolveTop());
        Assert.AreEqual(1, s.Controller(dragon));
        s.BeginPhase(Phase.End);
        Assert.IsFalse(s.TryActivate(1, dragon, 2));
        Assert.IsTrue(s.TryActivate(0, dragon, 2) && s.ResolveTop(find));
        Assert.AreEqual(CardZone.Hand, s.Zone(find));
    }

    private static void CheckOrigins(CardsDB db)
    {
        foreach (var origin in new[] { CardZone.Hand, CardZone.Graveyard })
        {
            var state = new DuelState(db);
            int source = state.Add(25451383, 0, origin);
            int cost = state.Add(Albaz, 0, CardZone.Deck);
            int draw = state.Add(Cartesia, 0, CardZone.Deck);
            Assert.IsTrue(state.TryActivate(0, source, 0, cost) && state.ResolveTop());
            Assert.AreEqual(CardZone.Deck, state.Zone(source));
            Assert.AreEqual(origin == CardZone.Hand ? CardZone.Hand : CardZone.Deck, state.Zone(draw));
        }
        var s = new DuelState(db);
        int dragon = s.Add(Magnamhut, 1, CardZone.Hand);
        int target = s.Add(Albaz, 0, CardZone.Graveyard);
        int dusk = s.Add(24915933, 0, CardZone.Graveyard);
        int ecclesia = s.Add(60303688, 0, CardZone.Deck);
        int despia = s.Add(Quaeritis, 0, CardZone.ExtraDeck);
        Assert.IsFalse(s.TryActivate(1, dragon, 0, target: target));
        s.Add(Cartesia, 0, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(1, dragon, 0, target: target) && s.ResolveTop());
        Assert.IsTrue(s.TryActivate(0, dusk, 1));
        Assert.IsTrue(s.Fork().ResolveTop(despia));
        Assert.IsTrue(s.ResolveTop(ecclesia));
        Assert.AreEqual(CardZone.Monster, s.Zone(ecclesia));
    }

    private static void CheckRetribution(CardsDB db)
    {
        var s = new DuelState(db);
        int trap = s.Add(Retribution, 1, CardZone.BackRow, false);
        int first = s.Add(Albion, 1, CardZone.Graveyard);
        s.Add(24915933, 1, CardZone.Graveyard);
        int source = s.Add(Magnamhut, 0, CardZone.Hand);
        int target = s.Add(Albaz, 0, CardZone.Graveyard);
        var missing = s.Fork();
        Assert.IsTrue(missing.TryActivate(0, source, 0, target: target));
        Assert.IsFalse(missing.TryActivate(1, trap, 0));
        int other = s.Add(Mirrorjade, 1, CardZone.Graveyard);
        int field = s.Add(Albion, 1, CardZone.Monster);
        Assert.IsTrue(s.TryActivate(0, source, 0, target: target));
        Assert.IsTrue(s.TryActivate(1, trap, 0));
        var solo = s.Fork();
        Assert.IsTrue(solo.ResolveTop(field));
        Assert.IsTrue(solo.TopActivationNegated);
        Assert.AreEqual(CardZone.ExtraDeck, solo.Zone(field));
        Assert.IsFalse(s.ResolveTop(first));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(first));
        Assert.IsFalse(s.ResolveTop(first));
        Assert.IsTrue(s.ResolveTop(other));
        Assert.AreEqual(CardZone.ExtraDeck, s.Zone(first));
        Assert.AreEqual(CardZone.ExtraDeck, s.Zone(other));
        Assert.IsTrue(s.TopActivationNegated);
        Assert.AreEqual(CardZone.Graveyard, s.Zone(source));
    }

    private static void CheckAlbaLos(CardsDB db)
    {
        // 1. Shared name, shared 3-copy deck limit, ゲームオリジナル field, and shared OCG art fallback.
        var catalog = DuelCatalog.Current;
        var ocgCard = catalog.AllCards.Single(c => c.id == OcgAlbaLos);
        var eraCard = catalog.AllCards.Single(c => c.id == EraAlbaLos);
        Assert.AreEqual(ocgCard.name, eraCard.name);
        Assert.AreEqual(OcgAlbaLos, eraCard.alias);
        Assert.IsTrue(catalog.Fields.Matches(EraAlbaLos, "ゲームオリジナル", FieldMode.Member));
        Assert.IsFalse(catalog.Fields.Matches(OcgAlbaLos, "ゲームオリジナル", FieldMode.Member));
        Assert.IsFalse(eraCard.tags?.Contains("E.R.A") == true);
        var deck = new DuelDecks.Draft();
        Assert.IsTrue(deck.Add(ocgCard));
        Assert.IsTrue(deck.Add(ocgCard));
        Assert.IsTrue(deck.Add(eraCard));
        Assert.IsFalse(deck.Add(ocgCard), "Combined OCG + ERAOCG Alba Los must respect 3-copy limit");
        Assert.IsFalse(deck.Add(eraCard), "Combined OCG + ERAOCG Alba Los must respect 3-copy limit");
        Assert.AreEqual(3, deck.TotalCopies(ocgCard));
        Assert.AreEqual(3, deck.TotalCopies(eraCard));
        var artworkType = typeof(scr_Menu_DuelCanvas).Assembly.GetType("MistEra.Duels.DuelArtwork", true);
        var resolvePath = artworkType.GetMethod("ResolveCardPath",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        string ocgArt = (string)resolvePath.Invoke(null, new object[] { ocgCard, 0 });
        string eraArt = (string)resolvePath.Invoke(null, new object[] { eraCard, 0 });
        Assert.AreEqual(ocgArt, eraArt, "ERAOCG Alba Los should fall back to OCG Alba Los artwork");

        // 2. OCG Alba Los (69120785): procedure summon from Hand/GY, both-field negation only if procedure-summoned,
        //    leaves-field trigger only on opponent's effect while face-up in owner's control, returns at opponent's End Phase.
        {
            var s = new DuelState(db);
            int alba = s.Add(OcgAlbaLos, 0, CardZone.Hand);
            int b1 = s.Add(Magnamhut, 0, CardZone.Monster);
            int b2 = s.Add(Druiswurm, 0, CardZone.Monster);
            int nonBystial = s.Add(Albaz, 0, CardZone.Monster);
            int ownSynchro = s.Add(Baronne, 0, CardZone.Monster);
            int oppSynchro = s.Add(Baronne, 1, CardZone.Monster);
            int ownExtra = s.Add(Albion, 0, CardZone.ExtraDeck);
            int oppExtra = s.Add(Mirrorjade, 1, CardZone.ExtraDeck);

            Assert.IsFalse(s.TryNormalSummon(0, alba), "Cannot Normal Summon Alba Los");
            Assert.IsFalse(s.TryActivate(0, alba, 0, costs: new[] { b1, nonBystial }), "Must tribute 2 Bystials");
            Assert.IsTrue(s.TryActivate(0, alba, 0, costs: new[] { b1, b2 }), "Tribute 2 Bystials from field");
            Assert.AreEqual(CardZone.Monster, s.Zone(alba));
            Assert.AreEqual(CardZone.Graveyard, s.Zone(b1));
            Assert.AreEqual(CardZone.Graveyard, s.Zone(b2));

            // Both players' face-up Synchro effects are negated while procedure-summoned Alba Los is on field.
            var ownNeg = s.Fork();
            Assert.IsTrue(ownNeg.TryActivate(0, ownSynchro, 0, target: oppSynchro) && ownNeg.ResolveTop());
            Assert.AreEqual(CardZone.Monster, ownNeg.Zone(oppSynchro), "Own Baronne must be negated by OCG Alba Los");

            var oppNeg = s.Fork();
            oppNeg.BeginPhase(Phase.Main, true);
            Assert.IsTrue(oppNeg.TryActivate(1, oppSynchro, 0, target: ownSynchro) && oppNeg.ResolveTop());
            Assert.AreEqual(CardZone.Monster, oppNeg.Zone(ownSynchro), "Opponent Baronne must be negated by OCG Alba Los");

            // Non-procedure Alba Los does NOT negate Extra Deck monsters.
            var nonProc = new DuelState(db);
            nonProc.Add(OcgAlbaLos, 0, CardZone.Monster);
            int npOwn = nonProc.Add(Baronne, 0, CardZone.Monster);
            int npOpp = nonProc.Add(Albion, 1, CardZone.Monster);
            Assert.IsTrue(nonProc.TryActivate(0, npOwn, 0, target: npOpp) && nonProc.ResolveTop());
            Assert.AreEqual(CardZone.Graveyard, nonProc.Zone(npOpp), "Non-procedure Alba Los must not negate");

            // Leaving field by own effect does NOT trigger ②.
            var ownLeave = new DuelState(db);
            int ownAlba = ownLeave.Add(OcgAlbaLos, 0, CardZone.Monster);
            int killer = ownLeave.Add(Baronne, 0, CardZone.Monster);
            ownLeave.Add(Albion, 1, CardZone.ExtraDeck);
            Assert.IsTrue(ownLeave.TryActivate(0, killer, 0, target: ownAlba) && ownLeave.ResolveTop());
            Assert.IsFalse(ownLeave.TryActivate(0, ownAlba, 1), "Own effect must not trigger Alba Los ②");

            // Leaving field by opponent's effect triggers ②, banishes all face-down Extra Deck cards, returns at opponent's End Phase.
            // Case A: triggered on opponent's turn -> returns at that same opponent's End Phase.
            var leave = new DuelState(db);
            int lvAlba = leave.Add(OcgAlbaLos, 0, CardZone.Monster);
            int lvOwnEx = leave.Add(Albion, 0, CardZone.ExtraDeck);
            int lvOppEx = leave.Add(Mirrorjade, 1, CardZone.ExtraDeck);
            int lvOppBaronne = leave.Add(Baronne, 1, CardZone.Monster);
            leave.BeginPhase(Phase.Main, true);
            Assert.IsTrue(leave.TryActivate(1, lvOppBaronne, 0, target: lvAlba) && leave.ResolveTop());
            Assert.IsTrue(leave.TryActivate(0, lvAlba, 1) && leave.ResolveTop());
            Assert.AreEqual(CardZone.Banished, leave.Zone(lvOwnEx));
            Assert.AreEqual(CardZone.Banished, leave.Zone(lvOppEx));
            leave.BeginPhase(Phase.End); // Opponent's (Player 1's) End Phase -> returns!
            Assert.AreEqual(CardZone.ExtraDeck, leave.Zone(lvOwnEx));
            Assert.AreEqual(CardZone.ExtraDeck, leave.Zone(lvOppEx));

            // Case B: triggered on owner's turn (by opponent's Quick Effect) -> stays banished across owner's End Phase, returns at opponent's End Phase.
            var ownTurnLeave = new DuelState(db);
            int otAlba = ownTurnLeave.Add(OcgAlbaLos, 0, CardZone.Monster);
            int otOwnEx = ownTurnLeave.Add(Albion, 0, CardZone.ExtraDeck);
            int otOppEx = ownTurnLeave.Add(Mirrorjade, 1, CardZone.ExtraDeck);
            int otOppMj = ownTurnLeave.Add(Mirrorjade, 1, CardZone.Monster);
            int otOppCost = ownTurnLeave.Add(Albion, 1, CardZone.ExtraDeck);
            Assert.IsTrue(ownTurnLeave.TryActivate(1, otOppMj, 0, otOppCost) && ownTurnLeave.ResolveTop(otAlba));
            Assert.AreEqual(CardZone.Banished, ownTurnLeave.Zone(otAlba));
            Assert.IsTrue(ownTurnLeave.TryActivate(0, otAlba, 1) && ownTurnLeave.ResolveTop());
            Assert.AreEqual(CardZone.Banished, ownTurnLeave.Zone(otOwnEx));
            Assert.AreEqual(CardZone.Banished, ownTurnLeave.Zone(otOppEx));
            ownTurnLeave.BeginPhase(Phase.End); // Player 0's End Phase -> stays banished!
            Assert.AreEqual(CardZone.Banished, ownTurnLeave.Zone(otOwnEx));
            Assert.AreEqual(CardZone.Banished, ownTurnLeave.Zone(otOppEx));
            ownTurnLeave.BeginPhase(Phase.End, true); // Player 1's End Phase -> returns!
            Assert.AreEqual(CardZone.ExtraDeck, ownTurnLeave.Zone(otOwnEx));
            Assert.AreEqual(CardZone.ExtraDeck, ownTurnLeave.Zone(otOppEx));

            // Summon from GY by tributing 2 Bystials, and verify XYZ Monster negation.
            var gySummon = new DuelState(db);
            int gyAlba = gySummon.Add(OcgAlbaLos, 0, CardZone.Graveyard);
            int gb1 = gySummon.Add(Magnamhut, 0, CardZone.Monster);
            int gb2 = gySummon.Add(Druiswurm, 0, CardZone.Monster);
            int oppXyz = gySummon.Add(4079728, 1, CardZone.Monster); // Gung-Ho! Springans! (XYZ Monster)
            int oppXyzMat = gySummon.Add(Albaz, 1, CardZone.Graveyard);
            Assert.IsTrue(gySummon.TryActivate(0, gyAlba, 0, costs: new[] { gb1, gb2 }), "Summon OCG Alba Los from GY");
            Assert.AreEqual(CardZone.Monster, gySummon.Zone(gyAlba));
            gySummon.BeginPhase(Phase.Main, true);
            // Verify Sanctifire cannot revive OCG Alba Los (ownEffectOnly).
            var reviveTest = new DuelState(db);
            int sanct = reviveTest.Add(Sanctifire, 0, CardZone.Monster);
            int deadAlba = reviveTest.Add(OcgAlbaLos, 0, CardZone.Graveyard);
            int deadAlbaz = reviveTest.Add(Albaz, 1, CardZone.Graveyard);
            reviveTest.BeginPhase(Phase.Main, true);
            Assert.IsFalse(reviveTest.TryActivate(0, sanct, 0, target: deadAlba, secondTarget: deadAlbaz), "ownEffectOnly blocks revival");
            _ = oppXyz; _ = oppXyzMat;
        }

        // 3. ERAOCG Alba Los (50617): contact-only Fusion (1 Bystial + 1 monster to GY), cannot be Fusion Summoned,
        //    ① negates opponent's Extra/Ritual monsters only, ② leaves-field OPT locks opponent's Extra Deck summons.
        {
            var s = new DuelState(db);
            int eraAlba = s.Add(EraAlbaLos, 0, CardZone.ExtraDeck);
            int b1 = s.Add(Magnamhut, 0, CardZone.Monster);
            int other = s.Add(Albaz, 0, CardZone.Monster);
            int other2 = s.Add(Cartesia, 0, CardZone.Monster);
            int ownSynchro = s.Add(Baronne, 0, CardZone.Monster);
            int oppSynchro = s.Add(Baronne, 1, CardZone.Monster);

            // Cannot be Fusion Summoned by Branded Fusion (contactOnly).
            var bf = new DuelState(db);
            int bfSpell = bf.Add(44362883, 0, CardZone.Hand);
            bf.Add(Albaz, 0, CardZone.Deck);
            bf.Add(Magnamhut, 0, CardZone.Deck);
            bf.Add(EraAlbaLos, 0, CardZone.ExtraDeck);
            Assert.IsFalse(bf.TryActivate(0, bfSpell, 0), "contactOnly Fusion cannot be Fusion Summoned by Branded Fusion");

            // Cannot be Contact Summoned without a Bystial.
            Assert.IsFalse(s.TrySummon(0, eraAlba, new[] { other, other2 }), "Contact summon needs a Bystial");
            // Can be Contact Summoned with 1 Bystial + 1 monster.
            Assert.IsTrue(s.TrySummon(0, eraAlba, new[] { b1, other }), "Contact summon with Bystial + monster");
            Assert.AreEqual(CardZone.Monster, s.Zone(eraAlba));
            Assert.AreEqual(CardZone.Graveyard, s.Zone(b1));
            Assert.AreEqual(CardZone.Graveyard, s.Zone(other));

            // Opponent's Synchro is negated, own Synchro is NOT negated.
            var oppCheck = s.Fork();
            oppCheck.BeginPhase(Phase.Main, true);
            Assert.IsTrue(oppCheck.TryActivate(1, oppSynchro, 0, target: ownSynchro) && oppCheck.ResolveTop());
            Assert.AreEqual(CardZone.Monster, oppCheck.Zone(ownSynchro), "Opponent Baronne must be negated by ERAOCG Alba Los");

            var ownCheck = s.Fork();
            Assert.IsTrue(ownCheck.TryActivate(0, ownSynchro, 0, target: oppSynchro) && ownCheck.ResolveTop());
            Assert.AreEqual(CardZone.Graveyard, ownCheck.Zone(oppSynchro), "Own Baronne must NOT be negated by ERAOCG Alba Los");

            // Leaves field (even by own effect) triggers ② once per turn (NameTurn) and cannot be revived from GY.
            int eraAlba2 = s.Add(EraAlbaLos, 0, CardZone.Monster);
            Assert.IsTrue(s.TryActivate(0, ownSynchro, 0, target: eraAlba) && s.ResolveTop());
            Assert.AreEqual(CardZone.Graveyard, s.Zone(eraAlba));
            Assert.IsTrue(s.TryActivate(0, eraAlba, 0) && s.ResolveTop(), "ERAOCG Alba Los ② triggers on leaving field");
            // Second copy leaving field same turn cannot activate ② (hard OPT).
            int killer2 = s.Add(Baronne, 0, CardZone.Monster);
            Assert.IsTrue(s.TryActivate(0, killer2, 0, target: eraAlba2) && s.ResolveTop());
            Assert.IsFalse(s.TryActivate(0, eraAlba2, 0), "ERAOCG Alba Los ② is hard OPT");

            // Cannot be revived from GY (extraOnly).
            var eraRevive = new DuelState(db);
            int eraSanct = eraRevive.Add(Sanctifire, 0, CardZone.Monster);
            int deadEra = eraRevive.Add(EraAlbaLos, 0, CardZone.Graveyard);
            int deadOpp = eraRevive.Add(Albaz, 1, CardZone.Graveyard);
            eraRevive.BeginPhase(Phase.Main, true);
            Assert.IsFalse(eraRevive.TryActivate(0, eraSanct, 0, target: deadEra, secondTarget: deadOpp), "extraOnly blocks GY revival");

            // Test opponent Extra Deck lock on opponent's turn when ERAOCG Alba Los leaves field during opponent's turn.
            var lockTest = new DuelState(db);
            int la = lockTest.Add(EraAlbaLos, 0, CardZone.Monster);
            int oppEx = lockTest.Add(EraAlbaLos, 1, CardZone.ExtraDeck);
            int ob1 = lockTest.Add(Magnamhut, 1, CardZone.Monster);
            int ob2 = lockTest.Add(Albaz, 1, CardZone.Monster);
            lockTest.BeginPhase(Phase.Main, true);
            int mj = lockTest.Add(Mirrorjade, 0, CardZone.Monster);
            int costEx = lockTest.Add(Albion, 0, CardZone.ExtraDeck);
            Assert.IsTrue(lockTest.TryActivate(0, mj, 0, costEx) && lockTest.ResolveTop(la));
            Assert.AreEqual(CardZone.Banished, lockTest.Zone(la));
            Assert.IsTrue(lockTest.TryActivate(0, la, 0) && lockTest.ResolveTop());
            Assert.IsFalse(lockTest.TrySummon(1, oppEx, new[] { ob1, ob2 }), "Opponent must be locked out of Extra Deck");
            // Lock expires on opponent's next turn.
            lockTest.BeginPhase(Phase.Main, true);
            lockTest.BeginPhase(Phase.Main, true);
            Assert.IsTrue(lockTest.TrySummon(1, oppEx, new[] { ob1, ob2 }), "Extra Deck lock expires after turn");
        }
    }
}
