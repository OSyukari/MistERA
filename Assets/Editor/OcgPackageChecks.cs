using System.Collections.Generic;
using System.Linq;
using MistEra.Duels;
using NUnit.Framework;

public static class OcgPackageChecks
{
    private const int Baldrake = 72656408, Verte = 70369116, DarkMagician = 46986414,
        RedEyes = 74677422, DmOfDestruction = 59400890, GazeOfTimaeus = 22283204,
        Dragoon = 37818794, FusionDestiny = 52947044, Dpe = 60461804,
        Albaz = 68468459, BrandedFusion = 44362883, Albion = 87746184,
        Baronne = 84815190, Cartesia = 95515789, Upstart = 70368879,
        Genni = 64756282, ElShaddollFusion = 6417578;

    public static void Run(CardsDB db)
    {
        CheckBaldrake(db);
        CheckVerteAndGenni(db);
        CheckDarkMagicianAndDragoon(db);
        CheckDpeAndFusionDestiny(db);
    }

    private static void CheckBaldrake(CardsDB db)
    {
        var s = new DuelState(db);
        int baldrake = s.Add(Baldrake, 0, CardZone.Hand);
        int graveDark = s.Add(Albaz, 1, CardZone.Graveyard);
        int foeLink = s.Add(Verte, 1, CardZone.ExtraDeck);
        int mat1 = s.Add(Albaz, 1, CardZone.Monster);
        int mat2 = s.Add(Cartesia, 1, CardZone.Monster);

        // Quick Effect in hand when opponent controls a monster.
        Assert.IsTrue(s.TryActivate(0, baldrake, 0, target: graveDark));
        Assert.IsTrue(s.ResolveTop());
        Assert.AreEqual(CardZone.Banished, s.Zone(graveDark));
        Assert.AreEqual(CardZone.Monster, s.Zone(baldrake));

        // Pass to opponent's Main Phase; opponent Link Summons Verte.
        s.BeginPhase(Phase.Main, true);
        int ownTribute = s.Add(Cartesia, 0, CardZone.Monster);
        Assert.IsTrue(s.TrySummon(1, foeLink, new[] { mat1, mat2 }));
        // Baldrake cannot Tribute itself.
        Assert.IsFalse(s.TryActivate(0, baldrake, 1, baldrake, foeLink));
        // Baldrake Tributes another LIGHT/DARK monster and banishes the Special Summoned Link Monster.
        Assert.IsTrue(s.TryActivate(0, baldrake, 1, ownTribute, foeLink));
        Assert.IsTrue(s.ResolveTop());
        Assert.AreEqual(CardZone.Graveyard, s.Zone(ownTribute));
        Assert.AreEqual(CardZone.Banished, s.Zone(foeLink));
    }

    private static void CheckVerteAndGenni(CardsDB db)
    {
        // Regression: Witchcrafter Genni still has generated copy abilities.
        var genniDef = db.GetDefinition(Genni);
        Assert.IsTrue(genniDef.abilities.Any(a => a.copiedFrom > 0), "Genni should retain copySpells abilities");

        // El Shaddoll Fusion is tagged FusionSpell so Verte can copy it too.
        var verteDef = db.GetDefinition(Verte);
        Assert.IsTrue(verteDef.abilities.Any(a => a.copiedFrom == BrandedFusion), "Verte should copy Branded Fusion");
        Assert.IsTrue(verteDef.abilities.Any(a => a.copiedFrom == ElShaddollFusion), "Verte should copy El Shaddoll Fusion");
        Assert.IsTrue(verteDef.abilities.Any(a => a.copiedFrom == FusionDestiny), "Verte should copy Fusion Destiny");

        var s = new DuelState(db);
        int m1 = s.Add(Albaz, 0, CardZone.Monster);
        int m2 = s.Add(Cartesia, 0, CardZone.Monster);
        int verte = s.Add(Verte, 0, CardZone.ExtraDeck);
        Assert.IsTrue(s.TrySummon(0, verte, new[] { m1, m2 }));

        // Effect 1: change a non-DARK face-up monster to DARK until End Phase; cannot target already-DARK monster.
        int lightMon = s.Add(Cartesia, 1, CardZone.Monster);
        int darkMon = s.Add(Albaz, 1, CardZone.Monster);
        Assert.IsFalse(s.TryActivate(0, verte, 0, target: darkMon), "Already DARK cannot be targeted");
        Assert.IsTrue(s.TryActivate(0, verte, 0, target: lightMon));
        Assert.IsTrue(s.ResolveTop());
        Assert.IsFalse(s.TryActivate(0, verte, 0, target: lightMon), "Once per turn");

        // Effect 2: pay 2000 LP, send Branded Fusion from Deck to GY, Fusion Summon Albion, then SS locked.
        int bf = s.Add(BrandedFusion, 0, CardZone.Deck);
        int dAlbaz = s.Add(Albaz, 0, CardZone.Deck);
        int dLight = s.Add(Cartesia, 0, CardZone.Deck);
        int albion = s.Add(Albion, 0, CardZone.ExtraDeck);
        int copyIdx = verteDef.abilities.FindIndex(a => a.copiedFrom == BrandedFusion);
        int beforeLp = s.Life(0);
        Assert.IsTrue(s.TryActivate(0, verte, copyIdx, bf));
        Assert.AreEqual(beforeLp - 2000, s.Life(0));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(bf));
        Assert.IsFalse(s.ResolveTop());
        Assert.IsTrue(s.ResolveTop(albion, materials: new[] { dAlbaz, dLight }));
        Assert.AreEqual(CardZone.Monster, s.Zone(albion));

        // Cannot Special Summon monsters for the rest of this turn.
        int extraBaldrake = s.Add(Baldrake, 0, CardZone.Hand);
        Assert.IsFalse(s.TryActivate(0, extraBaldrake, 0, target: dAlbaz), "Verte SS lock must block further Special Summons");
    }

    private static void CheckDarkMagicianAndDragoon(CardsDB db)
    {
        var s = new DuelState(db);
        int dm = s.Add(DarkMagician, 0, CardZone.Monster);
        int dmod = s.Add(DmOfDestruction, 0, CardZone.ExtraDeck);
        int dmod2 = s.Add(DmOfDestruction, 0, CardZone.ExtraDeck);
        s.Add(Albaz, 0, CardZone.Deck);
        int gazeDeck = s.Add(GazeOfTimaeus, 0, CardZone.Deck);
        int dragoon = s.Add(Dragoon, 0, CardZone.ExtraDeck);
        int upstart = s.Add(Upstart, 0, CardZone.Hand);

        // Cannot alt-summon Dark Magician of Destruction before a Spell is activated this turn.
        Assert.IsFalse(s.TryActivate(0, dmod, 0, dm));

        // Activate a Spell first.
        Assert.IsTrue(s.TryActivate(0, upstart, 0) && s.ResolveTop());

        // Now banish Dark Magician (Level 7 DARK Spellcaster) to inherent-summon Dark Magician of Destruction.
        Assert.IsTrue(s.TryActivate(0, dmod, 0, dm));
        Assert.AreEqual(CardZone.Banished, s.Zone(dm));
        Assert.AreEqual(CardZone.Monster, s.Zone(dmod));

        // Trigger search for The Gaze of Timaeus (mentions Dark Magician).
        Assert.IsTrue(s.TryActivate(0, dmod, 1));
        Assert.IsFalse(s.ResolveTop());
        Assert.IsTrue(s.ResolveTop(gazeDeck));
        Assert.AreEqual(CardZone.Hand, s.Zone(gazeDeck));

        // Once-per-turn procedure limit prevents summoning a second Dark Magician of Destruction this turn.
        int dmExtra = s.Add(DarkMagician, 0, CardZone.Monster);
        Assert.IsFalse(s.TryActivate(0, dmod2, 0, dmExtra), "Once per turn summon limit");

        // Activate The Gaze of Timaeus targeting Dark Magician of Destruction (treated as Dark Magician) -> Dragoon!
        Assert.IsTrue(s.TryActivate(0, gazeDeck, 0, target: dmod));
        Assert.IsFalse(s.ResolveTop());
        Assert.IsTrue(s.ResolveTop(dragoon, materials: new[] { dmod }));
        Assert.AreEqual(CardZone.ExtraDeck, s.Zone(dmod));
        Assert.AreEqual(CardZone.Monster, s.Zone(dragoon));

        // Dragoon summoned with 0 Normal Monsters (only Effect Monster dmod) cannot use its pop+burn effect.
        int foeMon = s.Add(Baronne, 1, CardZone.Monster);
        Assert.IsFalse(s.TryActivate(0, dragoon, 0), "0 Normal Monster materials -> 0 uses");

        // Dragoon cannot be targeted by either player's effects.
        int ownBaronne = s.Add(Baronne, 0, CardZone.Monster);
        Assert.IsFalse(s.TryActivate(0, ownBaronne, 0, target: dragoon), "Own player cannot target Dragoon");
        Assert.IsFalse(s.TryActivate(1, foeMon, 0, target: dragoon), "Opponent cannot target Dragoon");

        // Dragoon stays on field during the current turn's End Phase, then is banished during the NEXT turn's End Phase.
        s.BeginPhase(Phase.End);
        Assert.AreEqual(CardZone.Monster, s.Zone(dragoon), "Not banished on the same turn");
        s.BeginPhase(Phase.Main, true);
        s.BeginPhase(Phase.End);
        Assert.AreEqual(CardZone.Banished, s.Zone(dragoon), "Banished during End Phase of next turn");

        // Now test Dragoon Fusion Summoned with Dark Magician + Red-Eyes Black Dragon (2 Normal Monsters).
        var s2 = new DuelState(db);
        int hDm = s2.Add(DarkMagician, 0, CardZone.Hand);
        int hRebd = s2.Add(RedEyes, 0, CardZone.Hand);
        int drg = s2.Add(Dragoon, 0, CardZone.ExtraDeck);
        int foe1 = s2.Add(Baronne, 1, CardZone.Monster); // 3000 ATK
        int foe2 = s2.Add(Albaz, 1, CardZone.Monster);   // 1800 ATK
        int foe3 = s2.Add(Cartesia, 1, CardZone.Monster);
        // Use Branded Fusion? No, Branded Fusion needs Albaz. Use Shaddoll Fusion? No, needs Shaddoll.
        // Use Gaze of Timaeus targeting Dark Magician (1 Normal Monster) to test 1 use, and test negate + 1000 ATK!
        int gaze2 = s2.Add(GazeOfTimaeus, 0, CardZone.Hand);
        int fDm = s2.Add(DarkMagician, 0, CardZone.Monster);
        Assert.IsTrue(s2.TryActivate(0, gaze2, 0, target: fDm));
        Assert.IsFalse(s2.ResolveTop());
        Assert.IsTrue(s2.ResolveTop(drg, materials: new[] { fDm }));
        // 1 Normal Monster material -> 1 non-targeting destroy + burn!
        int oppLp = s2.Life(1);
        Assert.IsTrue(s2.TryActivate(0, drg, 0));
        Assert.IsFalse(s2.ResolveTop());
        Assert.IsTrue(s2.ResolveTop(foe1));
        Assert.AreEqual(CardZone.Graveyard, s2.Zone(foe1));
        Assert.AreEqual(oppLp - 3000, s2.Life(1), "Burn equals destroyed monster original ATK");
        // Second use blocked because only 1 Normal Monster was used.
        Assert.IsFalse(s2.TryActivate(0, drg, 0));

        // Test Dragoon negate + destroy + 1000 ATK gain.
        int foeUpstart = s2.Add(Upstart, 1, CardZone.Hand);
        s2.Add(Albaz, 1, CardZone.Deck);
        s2.BeginPhase(Phase.Main, true);
        Assert.IsTrue(s2.TryActivate(1, foeUpstart, 0));
        Assert.IsTrue(s2.TryActivate(0, drg, 1, hDm));
        Assert.AreEqual(CardZone.Graveyard, s2.Zone(hDm));
        Assert.IsTrue(s2.ResolveTop());
        Assert.AreEqual(4000, s2.VisibleAttack(0, drg), "Dragoon gains 1000 ATK permanently");
        Assert.IsTrue(s2.ResolveTop()); // negated Upstart resolves with no effect
    }

    private static void CheckDpeAndFusionDestiny(CardsDB db)
    {
        // DPE ATK debuff, non-targeting pop, and next-Standby-Phase self-revival.
        var s = new DuelState(db);
        int dpe = s.Add(Dpe, 0, CardZone.Monster);
        int foe = s.Add(Baronne, 1, CardZone.Monster); // 3000 ATK
        Assert.AreEqual(3000, s.VisibleAttack(0, foe), "0 HERO in GY -> 0 ATK loss");

        int gyHero = s.Add(Dpe, 0, CardZone.Graveyard);
        Assert.AreEqual(2800, s.VisibleAttack(0, foe), "1 HERO in GY -> -200 ATK");

        // DPE Quick Effect destroys 1 own card (itself) + 1 other card (foe).
        Assert.IsTrue(s.TryActivate(0, dpe, 0));
        Assert.IsFalse(s.ResolveTop());
        Assert.IsFalse(s.ResolveTop(dpe));
        Assert.IsTrue(s.ResolveTop(foe));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(dpe));
        Assert.AreEqual(CardZone.Graveyard, s.Zone(foe));

        // DPE destroyed trigger schedules Standby Phase revival on the next turn.
        Assert.IsTrue(s.TryActivate(0, dpe, 1) && s.ResolveTop());
        // Advance to opponent's Standby Phase -> scheduled revival triggers!
        s.BeginPhase(Phase.Standby, true);
        Assert.IsTrue(s.PendingChoice, "Standby Phase revival should prompt for a Destiny HERO in GY");
        Assert.IsTrue(s.ResolveTop(dpe));
        Assert.AreEqual(CardZone.Monster, s.Zone(dpe));

        // Verify DPE cannot activate destroy when it is the only card on the entire field.
        var solo = new DuelState(db);
        int soloDpe = solo.Add(Dpe, 0, CardZone.Monster);
        Assert.IsFalse(solo.TryActivate(0, soloDpe, 0), "Needs at least 2 cards on field");

        // Verify Fusion Destiny definition is loaded and valid.
        var fd = db.GetDefinition(FusionDestiny);
        Assert.IsNotNull(fd);
        Assert.IsTrue(fd.tags.Contains("FusionSpell"));
    }
}
